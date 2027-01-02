using System.Globalization;
using System.Text.Json;
using static WorldsYetUnseen.PlayCheck.GameDriver;

namespace WorldsYetUnseen.PlayCheck;

/// <param name="Seconds">Expected time in the foreground.</param>
/// <param name="OnRequest">A long run that starts only when it is named.</param>
internal sealed record PlayRun(string Name, int Seconds, Action<Checks> Body, bool OnRequest = false);

/// <param name="contains">Whether the checked build contains a name. For features that no panel shows.</param>
/// <param name="gameInterface">All runs use the interface inside the game instead of the separate panels.</param>
/// <param name="launch">Starts the game with exactly these arguments and environment variables.</param>
internal sealed partial class Checks(Report report, string data, Func<string, bool> contains, bool gameInterface,
    Func<string[], Dictionary<string, string>, IGame> launch)
{
    // The most telling runs come first, so an early stop loses little. Later runs may use the world of an earlier one.
    internal static readonly PlayRun[] All =
    [
        new("interface", 190, static checks => checks.InterfaceInTheGame(), OnRequest: true),
        new("menus", 12, static checks => checks.Menus()),
        new("name", 45, static checks => checks.NameAndEffects()),
        new("open-valley", 20, static checks =>
        {
            checks.Viewpoint("open-valley", measure: true);
            checks.FadeDraws("open-valley");
        }),
        new("sharp", 15, static checks => checks.Sharpness()),
        new("waypoints", 45, static checks => checks.Waypoints()),
        new("power", 30, static checks => checks.Power()),
        new("cave", 26, static checks => checks.CaveDown()),
        new("cave-continue", 15, static checks => checks.CaveUp()),
        new("coal", 15, static checks => checks.Coal()),
        new("fog", 8, static checks => checks.Fog()),
        new("brightness", 22, static checks => checks.Brightness()),
        new("ground", 22, static checks => checks.Ground()),
        new("shadows", 22, static checks => checks.PropShadows()),
        new("solid", 24, static checks => checks.SolidTrees()),
        new("ridge-layers", 13, static checks => checks.Viewpoint("ridge-layers", measure: false)),
        new("autosave", 340, static checks => checks.AutosaveAfterLanding(), OnRequest: true),
        new("viewpoints", 150, static checks => checks.FixedViewpoints(), OnRequest: true),
    ];

    internal const string WorldName = "testwelt";
    private const string Scanner = "OreScanner", Beacon = "HomeBeacon", WaypointList = "WaypointState", PowerSupply = "PowerGrid";
    private const string FullResolution = "DisplayScale", Autosave = "AutosavePrompt", CoalWorlds = "HasCoal";
    private const string DistantProps = "DistantInstanceCapacity";
    private const string FadeOption = "WYU_WP16_FADE", DrawPeakOption = "WYU_WP16_DRAW_PEAK";
    private const string GravelOption = "WYU_GRAVEL_GROUND", ShadowOption = "--preview-prop-shadows", ShadowRow = "Tree and rock shadows";
    private const double MinimumWalk = 5, MinimumFps = 50, MinimumFogChange = 8, MinimumGravelChange = 2;
    // The engine drops the fade above 2,048 fading runs. Every run is one draw, so this keeps a margin.
    private const double MaximumFadeDraws = 1500;
    // Text panels cover the left side, at 150 % display scale up to 56 % of the width. Pictures are measured to the right of them.
    private const double Left = .58, Right = .98;
    private static readonly Region View = new(Left, .1, Right, .95), GroundArea = new(Left, .7, Right, .95);
    // Trees and rocks stand in the lower half of open-valley, and the low sun throws their shadows towards the eye.
    private static readonly Region ShadowArea = new(Left, .5, Right, .95);
    // An estimate until the first run on the reference machine: one near tree shadow alone covers more.
    private const double ShadowLevels = 8, MinimumShadowShare = .02;
    private readonly Func<string[], Dictionary<string, string>, IGame> start =
        gameInterface ? (arguments, environment) => launch([.. arguments, InterfaceOption], environment) : launch;
    private string _run = "";

    private string Worlds => Path.Combine(data, "horizon");
    private string Caves => Path.Combine(data, "cave");

    internal void Run(PlayRun run)
    {
        _run = run.Name;
        _logStart = File.Exists(GameLog) ? new FileInfo(GameLog).Length : 0;
        run.Body(this);
        if (gameInterface)
            InterfaceStays();
    }

    private void Menus()
    {
        StartFresh(Worlds);
        using var game = Open(Worlds);
        game.UntilText("Free Test World", 30);
        game.Select("New Far Horizon World", Key.Up);
        game.Press(Key.Enter);
        game.UntilText("Type up to 20 digits");
        game.Press(Key.Enter);
        game.EnterWorld();
        var small = game.ClientSize;

        OpenPauseMenu(game);
        Check("Pause menu lists the keys", 335, "Controls page opens and Esc returns", () =>
        {
            game.Select("Controls");
            game.Press(Key.Enter);
            game.UntilText("WASD move");
            game.Press(Key.Escape);
            game.Until(() => MenuText.Selected(game.Sidebar) == "Controls", "the pause menu");
            return "shown";
        });
        game.Select("Settings");
        game.Press(Key.Enter);
        game.UntilText("Settings | ");
        game.Adjust("Window", "1280x720");
        Check("Brightness can be set", 346, "150 % is shown", () =>
        {
            game.Adjust("Brightness", "150%");
            game.Adjust("Brightness", "100%", Key.Left);
            return "150 % and back to 100 %";
        });
        Check("Sky and hills can be chosen", 343, "Clouds High and Distant hills On are saved", () =>
        {
            game.Select("Sky and hills");
            game.Press(Key.Enter);
            game.UntilText("Night sky");
            game.Adjust("Clouds", "High");
            game.Adjust("Distant hills", "On");
            if (contains(ShadowOption))
                game.Adjust(ShadowRow, "On");
            game.Press(Key.Escape);
            game.UntilText("Sky and hills On");
            return "chosen";
        });
        Check("A key can be changed", 379, "filling terrain moves from Q to K", () =>
        {
            game.Select("Keys");
            game.Press(Key.Enter);
            game.UntilText("Page 1/");
            game.Press(Key.Right);
            game.UntilText(": World");
            game.Select("Fill: ");
            game.Press(Key.Enter);
            game.UntilText("Press the new key for \"Fill\"");
            game.Press(Key.K);
            game.UntilText("> Fill: K");
            game.Press(Key.Escape);
            game.UntilText("Keys Changed");
            return "K";
        });
        game.Select("Apply");
        game.Press(Key.Enter);
        Check("Window size changes in a running world", 335, "client area grows from 960x540 to 1280x720", () =>
        {
            game.UntilText("Settings saved");
            game.TryUntil(() => game.ClientSize != small, 3);
            var large = game.ClientSize;
            Require(Math.Abs(large.Width / (double)small.Width - 4 / 3d) < .01 && Math.Abs(large.Height / (double)small.Height - 4 / 3d) < .01,
                $"{small.Width}x{small.Height} became {large.Width}x{large.Height}");
            using var saved = JsonDocument.Parse(File.ReadAllBytes(SettingsFile(Worlds)));
            Require(saved.RootElement.GetProperty("sizeIndex").GetInt32() == 1 && saved.RootElement.GetProperty("clouds").GetString() == "High" &&
                saved.RootElement.GetProperty("distantHills").GetBoolean(), "settings.json does not contain the chosen values");
            return $"{large.Width}x{large.Height}";
        });
        Check("Shadows of trees and rocks can be chosen", 44, "the choice is saved", () =>
        {
            RequireFeature(contains(ShadowOption), "This build has no shadows of trees and rocks.");
            using var saved = JsonDocument.Parse(File.ReadAllBytes(SettingsFile(Worlds)));
            Require(saved.RootElement.TryGetProperty("propShadows", out var shadows) && shadows.ValueKind == JsonValueKind.True,
                "settings.json does not contain the choice");
            return "saved";
        });
        Check("Hints show the changed key", 379, "settings.json and the Controls page name K", () =>
        {
            using var saved = JsonDocument.Parse(File.ReadAllBytes(SettingsFile(Worlds)));
            Require(saved.RootElement.TryGetProperty("keys", out var keys) && keys.TryGetProperty("Fill", out var fill) && fill.GetString() == "K",
                "settings.json does not contain the changed key");
            game.Select("Controls");
            game.Press(Key.Enter);
            game.UntilText("K add terrain");
            game.Press(Key.Escape);
            game.Until(() => MenuText.Selected(game.Sidebar) == "Controls", "the pause menu");
            return "shown";
        });
        Check("Full screen and back without a restart", 378, "the picture covers the monitor, then 1280x720 again", () =>
        {
            var windowed = game.ClientSize;
            var monitor = game.MonitorSize;
            ApplyWindow("Full screen", Key.Right);
            game.TryUntil(() => Covers(game.ClientSize, monitor), 3);
            var full = game.ClientSize;
            Require(Covers(full, monitor), $"{full.Width}x{full.Height} on a monitor of {monitor.Width}x{monitor.Height}");
            ApplyWindow("1280x720", Key.Left);
            game.TryUntil(() => game.ClientSize == windowed, 3);
            Require(game.ClientSize == windowed, $"{windowed.Width}x{windowed.Height} came back as {game.ClientSize.Width}x{game.ClientSize.Height}");
            return $"{full.Width}x{full.Height} and back";

            void ApplyWindow(string value, Key direction)
            {
                game.Select("Settings", Key.Up);
                game.Press(Key.Enter);
                game.UntilText("Settings | ");
                game.Adjust("Window", value, direction);
                game.Select("Apply", Key.Up);
                game.Press(Key.Enter);
                game.UntilText("Settings saved");
            }

            // Windows can round sizes by one pixel when it enlarges the picture.
            static bool Covers((int Width, int Height) client, (int Width, int Height) monitor) =>
                Math.Abs(client.Width - monitor.Width) <= 1 && Math.Abs(client.Height - monitor.Height) <= 1;
        });
        game.Select("Resume", Key.Up);
        game.Press(Key.Enter);
        var picture = game.CaptureView();
        Check("The world is drawn in the new size", 335, "picture is not uniform (deviation above 3)", () =>
        {
            var deviation = picture.Brightness(View).Deviation;
            Require(deviation > 3, Invariant($"deviation {deviation:F1}"));
            return Invariant($"deviation {deviation:F1}");
        });
        report.AddPicture("menu-resized", "After changing the window to 1280x720 in the running world", picture);
        OpenPauseMenu(game);
        Check("Save and Leave closes the game", 335, "exit code 0", () =>
        {
            game.Select("Save and Leave");
            game.Press(Key.Enter);
            game.ExpectExit();
            return "exit code 0";
        });
    }

    private void NameAndEffects()
    {
        using var game = Open(Worlds);
        SelectSavedWorld(game);
        Check("World name is saved", 339, $"file next to the world contains \"{WorldName}\"", () =>
        {
            game.Press(Key.F2);
            game.UntilText("Name this world");
            // A repeated run finds the name of the first attempt.
            for (var count = 0; count < 24 && !game.Sidebar.Contains("> _", StringComparison.Ordinal); count++)
                game.Press(Key.Backspace);
            game.Type(WorldName);
            game.UntilText($"> {WorldName}_");
            game.Press(Key.Enter);
            game.UntilText("World name saved.");
            game.UntilText($"> Continue {WorldName}");
            var files = Directory.GetFiles(Path.Combine(Worlds, "worlds", "v2"), "*.name");
            Require(files.Length == 1 && File.ReadAllText(files[0]) == WorldName, $"{files.Length} name files");
            return WorldName;
        });
        SelectSavedWorld(game);
        game.Press(Key.Enter);
        game.EnterWorld();
        Check("Chosen effects are drawn", 343, "the status names clouds and distant hills as active", () =>
        {
            game.Wait(2000);
            OpenPauseMenu(game);
            game.Select("Settings");
            game.Press(Key.Enter);
            game.Select("Sky and hills");
            game.Press(Key.Enter);
            game.UntilText($"Active now: stars, clouds (high quality), distant hills{(contains(ShadowOption) ? ", tree and rock shadows" : "")}", 10);
            game.Press(Key.Escape);
            game.UntilText("Settings | ");
            game.Press(Key.Escape);
            game.UntilText("WYU paused");
            game.Press(Key.Escape);
            return "active";
        });
        report.AddPicture("effects-menu", "Clouds and distant hills chosen in the settings menu", game.CaptureView());
        Check("A flight with chosen effects reaches the globe", 42, "the injection starts within 60 s", () =>
        {
            game.Press(Key.F6);
            game.UntilText("Flight: ", 20);
            game.UntilText("Flight: Injection", 60);
            // No text names the drawn effects in flight, so a person must look at this picture.
            report.AddPicture("effects-flight", "High clouds over the globe in flight. Without them this is a fault", game.CaptureView());
            return OneLine(game.Sidebar);
        });
        // Escape during a flight ends the session without saving.
        if (game.Sidebar.Contains("Flight: ", StringComparison.Ordinal))
        {
            game.Press(Key.Escape);
            game.ExpectExit();
        }
        else
            game.Close();
    }

    private void Fog()
    {
        using var game = OpenCopy("fog", 100);
        ShowTestActions(game);
        ChooseTestAction(game, "Clear weather");
        var clear = game.Capture();
        ChooseTestAction(game, "Dense fog");
        var dense = game.Capture();
        report.AddPicture("fog-clear", "Clear weather, chosen with F2", clear);
        report.AddPicture("fog-dense", "Dense fog, chosen with F2. The menu is still open", dense);
        // The world stands still behind the menu, so only the weather differs.
        Check("Dense fog is visible behind the open menu", 347, Invariant($"a tenth of the height changes by at least {MinimumFogChange:0} of 255"), () =>
        {
            RequireFeature(game.Sidebar.Contains("Now: ", StringComparison.Ordinal), "This build does not name the active weather.");
            var change = clear.LargestBandDifference(dense, Left, Right);
            Require(change >= MinimumFogChange, Invariant($"change {change:F1}"));
            return Invariant($"change {change:F1}");
        });
        Check("The menu names the weather", 347, "\"Dense fog (test) · fog 96%\"", () =>
        {
            RequireFeature(game.Sidebar.Contains("Now: ", StringComparison.Ordinal), "This build does not name the active weather.");
            game.UntilText("Dense fog (test) · fog 96%");
            return MenuText.Lines(game.Sidebar).First(static line => line.StartsWith("Now: ", StringComparison.Ordinal));
        });
        game.Press(Key.F2);
        game.Close();
    }

    private void Brightness()
    {
        var means = new List<double>();
        foreach (var percent in (int[])[50, 100, 200])
        {
            using var game = OpenCopy($"brightness-{percent}", percent);
            if (percent == 50)
            {
                // Older builds ignore the value in the file.
                OpenPauseMenu(game);
                game.Select("Settings");
                game.Press(Key.Enter);
                game.UntilText("Settings | ");
                var known = game.Sidebar.Contains("Brightness 50%", StringComparison.Ordinal);
                game.Press(Key.Escape);
                game.UntilText("WYU paused");
                game.Press(Key.Escape);
                if (!known)
                {
                    Check("Brightness changes the picture", 346, "50 % darker, 200 % brighter", () => throw new FeatureMissingException("This build has no brightness setting."));
                    game.Close();
                    return;
                }
            }
            var picture = game.CaptureView();
            means.Add(picture.Brightness(View).Mean);
            report.AddPicture($"brightness-{percent}", $"Brightness {percent} %, same world and place", picture);
            game.Close();
        }
        Check("Brightness changes the picture", 346, "50 % at least a tenth darker and 200 % at least a tenth brighter than 100 %", () =>
        {
            var seen = Invariant($"mean {means[0]:F0} / {means[1]:F0} / {means[2]:F0} of 255");
            Require(means[0] <= .9 * means[1] && means[2] >= 1.1 * means[1], seen);
            return seen;
        });
    }

    private void Viewpoint(string view, bool measure)
    {
        using var game = start(["--scene-view", view], measure ? new() { [DrawPeakOption] = "1" } : []);
        game.EnterWorld();
        report.AddPicture(view, $"Viewpoint {view}: ridges{(contains(DistantProps) ? ", with trees and rocks on the distant hills" : "")}", game.CaptureView());
        game.Press(Key.F1);
        game.Until(() => MenuText.Position(game.Performance) is not null, "the F1 position");
        if (measure)
            Check($"Frame rate with trees on distant hills at {view}", 349, Invariant($"at least {MinimumFps:0} pictures per second over 5 s"), () =>
            {
                RequireFeature(contains(DistantProps), "This build has no trees on distant hills.");
                game.Press(Key.F3);
                game.Until(() => game.Console.Length != 0, "the console");
                game.Type("profile 5");
                game.Press(Key.Enter);
                game.Until(() => MenuText.ObservedFps(game.Console) is not null, "a measurement", 12);
                var fps = MenuText.ObservedFps(game.Console)!.Value;
                Require(fps >= MinimumFps, Invariant($"{fps:F1} pictures per second"));
                return Invariant($"{fps:F1} pictures per second");
            });
        if (game.Console.Length != 0)
        {
            game.Press(Key.F3);
            game.Until(() => game.Console.Length == 0 && MenuText.Position(game.Performance) is not null, "the closed console");
        }
        Check($"Walking works at {view}", 337, Invariant($"at least {MinimumWalk:0} m in 4 s"), () =>
        {
            var from = game.Position();
            game.Hold(Key.W, 4);
            var walked = MenuText.Distance(from, game.Position());
            Require(walked >= MinimumWalk, Invariant($"{walked:F1} m, panel \"{OneLine(game.Sidebar)}\""));
            return Invariant($"{walked:F1} m");
        });
        Check($"Takeoff works at {view}", 337, "the flight starts within 20 s", () =>
        {
            game.Press(Key.F6);
            game.Until(() => game.Sidebar.Contains("Flight: ", StringComparison.Ordinal) ||
                game.Sidebar.Contains("Takeoff blocked", StringComparison.Ordinal), "a takeoff", 20);
            Require(game.Sidebar.Contains("Flight: ", StringComparison.Ordinal), OneLine(game.Sidebar));
            return OneLine(game.Sidebar);
        });
        // Escape during a flight ends the session without saving.
        if (game.Sidebar.Contains("Flight: ", StringComparison.Ordinal))
        {
            game.Press(Key.Escape);
            game.ExpectExit();
        }
        else
            game.Close();
    }

    // The log of a game is complete only after the run has closed it.
    private void FadeDraws(string view) =>
        Check($"Fading plants stay within the draw limit at {view}", 44, Invariant($"at most {MaximumFadeDraws:0} draws while the world appears and while walking"), () =>
        {
            RequireFeature(contains(FadeOption), "This build does not fade plants.");
            var draws = MenuText.PeakPropDraws(File.ReadAllText(GameLog));
            Require(draws is > 0 and <= MaximumFadeDraws, Invariant($"{draws ?? 0:0} draws"));
            return Invariant($"{draws:0} draws");
        });

    private void CaveDown()
    {
        StartFresh(Caves);
        using var game = Open(Caves);
        game.UntilText("Free Test World", 30);
        game.Select("New Cave World", Key.Up);
        game.Press(Key.Enter);
        game.EnterWorld();
        var surface = Radius(game);
        File.WriteAllText(Path.Combine(Caves, "surface.txt"), surface.ToString("R", CultureInfo.InvariantCulture));
        game.Hold(Key.W, 9);
        Check("The game offers the way out deep in the cave", 338, "at least 10 m below the start with \"Space climb to the surface\"", () =>
        {
            game.UntilText("Space climb to the surface", 6);
            var depth = surface - Radius(game);
            Require(depth >= 10, Invariant($"{depth:F1} m deep"));
            return Invariant($"{depth:F1} m deep");
        });
        Check("The scanner finds ore in the cave", 356, "\"Scanner: Ember ore\" with a distance of at most 5 m", () =>
        {
            RequireFeature(contains(Scanner), "This build has no scanner.");
            Scan(game, "Scanner: Ember ore ");
            var distance = MenuText.NumberAfter(game.Sidebar, "Scanner: Ember ore ");
            Require(distance is <= 5, OneLine(game.Sidebar));
            return OneLine(game.Sidebar);
        });
        // The walk ends at a wall that would fill the whole picture.
        game.Hold(Key.S, 1);
        report.AddPicture("cave-deep", "At the bottom of the cave shaft", game.Capture());
        Check("Sound output runs in the cave", 345, "no device error and no refused sounds", () =>
        {
            game.Press(Key.F3);
            game.Until(() => game.Console.Length != 0, "the console");
            game.Type("audio status");
            game.Press(Key.Enter);
            game.Until(() => game.Console.Contains("Audio preview: ", StringComparison.Ordinal), "the audio status");
            var status = MenuText.Lines(game.Console).Last(static line => line.StartsWith("Audio preview: ", StringComparison.Ordinal));
            Require(status.Contains("error 0x00000000", StringComparison.Ordinal) && status.EndsWith("queue refusals 0", StringComparison.Ordinal), status);
            return status;
        });
        if (game.Console.Length != 0)
            game.Press(Key.F3);
        game.Until(() => game.Console.Length == 0, "the closed console");
        Check("Digging gives stone and filling uses it", 368, "up to three digs add stone, one fill takes some of it", () =>
        {
            game.UntilText("E mine", 6);
            RequireFeature(MenuText.Stone(game.Sidebar) is not null, "This build has no stone.");
            // Terrain closer than 3.5 m cannot be edited.
            for (var step = 0; step < 4 && !game.TryUntil(() => game.Sidebar.Contains("Target: ", StringComparison.Ordinal), 1); step++)
                game.Hold(Key.S, .4);
            var before = MenuText.Stone(game.Sidebar) ?? 0;
            var dug = before;
            for (var dig = 0; dig < 3; dig++)
                dug = Edit(Key.E, dug);
            Require(dug > before, $"stone stayed at {dug}");
            var filled = Edit(Key.Q, dug);
            Require(filled < dug, $"stone went from {dug} to {filled}, panel \"{OneLine(game.Sidebar)}\"");
            File.WriteAllText(Path.Combine(Caves, "stone.txt"), filled.ToString(CultureInfo.InvariantCulture));
            return $"stone {before}, {dug} after digging, {filled} after filling";

            int Edit(Key key, int carried)
            {
                game.Press(key);
                game.TryUntil(() => MenuText.Stone(game.Sidebar) is { } now && now != carried, 3);
                return MenuText.Stone(game.Sidebar) ?? carried;
            }
        });
        Check("Saving works deep in the cave", 338, "F10 saves and closes with exit code 0", () =>
        {
            game.Press(Key.F10);
            game.ExpectExit();
            return "exit code 0";
        });
    }

    private void CaveUp()
    {
        var file = Path.Combine(Caves, "surface.txt");
        if (!File.Exists(file))
            throw new CheckFailedException("The cave run did not leave a saved world.");
        var surface = double.Parse(File.ReadAllText(file), CultureInfo.InvariantCulture);
        using var game = Open(Caves);
        SelectSavedWorld(game);
        game.Press(Key.Enter);
        game.EnterWorld();
        var stone = Path.Combine(Caves, "stone.txt");
        if (File.Exists(stone))
            Check("Stone is saved with the world", 368, "the same amount as before the save", () =>
            {
                var saved = File.ReadAllText(stone);
                game.Until(() => MenuText.Stone(game.Sidebar) is not null, "the carried stone", 8);
                Require(MenuText.Stone(game.Sidebar) == int.Parse(saved, CultureInfo.InvariantCulture), $"saved {saved}, now {MenuText.Stone(game.Sidebar)}");
                return $"{saved} stone";
            });
        Check("Space leads back to the surface after Continue", 338, "less than 3 m below the start within 35 s", () =>
        {
            var depth = surface - Radius(game);
            Require(depth >= 10, Invariant($"the saved place is only {depth:F1} m deep"));
            game.Press(Key.Space);
            game.Until(() => surface - Radius(game) < 3 && !game.Sidebar.Contains("Climbing exit rope", StringComparison.Ordinal), "the surface", 35);
            return Invariant($"from {depth:F1} m to {surface - Radius(game):F1} m");
        });
        report.AddPicture("cave-out", "After the climb out of the cave", game.Capture());
        game.Close();
    }

    private void Sharpness()
    {
        const int EffectPixels = 1920 * 1080;
        using var game = OpenCopy("sharp", 100, clouds: true);
        Check("The game draws every pixel of its window", 377, "the window uses physical pixels, 960x540 at the display scale", () =>
        {
            RequireFeature(contains(FullResolution), "This build draws in the size that Windows reports.");
            var (scale, physical) = game.Display;
            var (width, height) = game.ClientSize;
            var seen = Invariant($"{width}x{height} at {100 * scale:0} %{(physical ? "" : ", enlarged by Windows")}");
            Require(physical && Math.Abs(width - 960 * scale) <= 1 && Math.Abs(height - 540 * scale) <= 1, seen);
            return seen;
        });
        // More pixels than the sky effects can draw must not switch them off.
        Check("Clouds stay in the largest window", 377, "the status names clouds as active at 1600x900", () =>
        {
            RequireFeature(contains(FullResolution), "This build draws in the size that Windows reports.");
            var small = game.ClientSize;
            OpenPauseMenu(game);
            game.Select("Settings");
            game.Press(Key.Enter);
            game.Adjust("Window", "1280x720");
            // The menu offers only sizes that fit on the display.
            game.Press(Key.Right);
            RequireFeature(game.TryUntil(() => game.Sidebar.Contains("Window 1600x900", StringComparison.Ordinal), 1), "1600x900 does not fit on this display.");
            game.Select("Apply");
            game.Press(Key.Enter);
            game.UntilText("Settings saved");
            game.Until(() => game.ClientSize.Width > small.Width * 1.6, "the large window");
            game.Select("Resume", Key.Up);
            game.Press(Key.Enter);
            game.Wait(2000);
            OpenPauseMenu(game);
            game.Select("Settings");
            game.Press(Key.Enter);
            game.Select("Sky and hills");
            game.Press(Key.Enter);
            game.UntilText("Active now: stars, clouds (high quality)", 10);
            game.Press(Key.Escape);
            game.UntilText("Settings | ");
            game.Press(Key.Escape);
            game.UntilText("WYU paused");
            game.Press(Key.Escape);
            var (width, height) = game.ClientSize;
            RequireFeature(width * height > EffectPixels, Invariant($"active, but {width}x{height} is too small to need the limit"));
            return Invariant($"active at {width}x{height}");
        });
        report.AddPicture("sharp", "High clouds in the largest window. Edges and text must be sharp", game.CaptureView());
        game.Close();
    }

    private void Coal()
    {
        if (!contains(CoalWorlds))
        {
            Check("The scanner finds coal", 363, "coal within 5 m", () => throw new FeatureMissingException("This build has no coal in the ground."));
            return;
        }
        var root = Path.Combine(data, "coal");
        StartFresh(root);
        using var game = Open(root);
        game.UntilText("Free Test World", 30);
        game.Select("New Test World", Key.Up);
        game.Press(Key.Enter);
        // The offered seed 42 decides where the coal lies.
        game.UntilText("Type up to 20 digits");
        game.Press(Key.Enter);
        game.EnterWorld();
        Check("The scanner finds coal", 363, "coal within 5 m in a known cave of seed 42", () =>
        {
            game.Command("teleport 4122 0 36", "Teleported.", 15);
            Scan(game, " coal cell");
            return OneLine(game.Sidebar);
        });
        report.AddPicture("coal", "A cave with coal in the ground nearby", game.Capture());
        game.Close();
    }

    // The game saves by itself after five minutes, so this run mostly waits.
    private void AutosaveAfterLanding()
    {
        const int DueSeconds = 300, SaveSeconds = 45;
        if (!contains(Autosave))
        {
            Check("An autosave after a landing opens again", 381, "the world continues", () => throw new FeatureMissingException("This build has no autosave."));
            return;
        }
        var root = Path.Combine(data, "autosave");
        StartFresh(root);
        (double X, double Y, double Z) landed = default;
        var saved = false;
        using (var game = Open(root))
        {
            game.UntilText("Free Test World", 30);
            game.Select("New Far Horizon World", Key.Up);
            game.Press(Key.Enter);
            game.UntilText("Type up to 20 digits");
            game.Press(Key.Enter);
            game.EnterWorld();
            Check("A flight lands again", 381, "\"Touchdown confirmed\" within 90 s", () =>
            {
                game.Press(Key.F6);
                game.UntilText("Flight: ", 20);
                game.UntilText("Touchdown confirmed", 90);
                game.Until(() => MenuText.Position(game.Performance) is not null, "the F1 position");
                landed = game.Position();
                return "landed";
            });
            Check("The game saves by itself after the landing", 381, Invariant($"an autosave within {DueSeconds + SaveSeconds} s"), () =>
            {
                Require(landed != default, "no landing");
                // This file lists an autosave and follows after the complete state.
                var autosaves = Path.Combine(root, "worlds", "autosave");
                game.Until(() => Directory.Exists(autosaves) &&
                    Directory.EnumerateFiles(autosaves, "*.wyu", SearchOption.AllDirectories).Any(), "an autosave", DueSeconds + SaveSeconds);
                OpenPauseMenu(game);
                game.UntilText("Autosaved ", 15);
                saved = true;
                return "saved";
            });
            if (!game.Sidebar.Contains("WYU paused", StringComparison.Ordinal))
                OpenPauseMenu(game);
            // Leaving without a manual save keeps only the autosave.
            game.Select("Leave");
            game.Press(Key.Enter);
            if (game.TryUntil(() => game.Sidebar.Contains("Leave without saving?", StringComparison.Ordinal), 2))
                game.Press(Key.Enter);
            game.ExpectExit();
        }
        if (!saved)
            return;
        using (var game = Open(root))
        {
            game.UntilText("Free Test World", 30);
            game.Select("Continue ");
            game.UntilText("Newer autosave", 10);
            game.Press(Key.Enter);
            game.UntilText("Autosave found", 10);
            Check("An autosave after a landing opens again", 381, "the world continues within 1 m of the landing", () =>
            {
                game.Press(Key.Enter);
                game.EnterWorld();
                var distance = MenuText.Distance(landed, game.Position());
                Require(distance <= 1, Invariant($"{distance:F1} m from the landing"));
                return Invariant($"{distance:F1} m from the landing");
            });
            game.Close();
        }
    }

    private void Waypoints()
    {
        const string Home = "Home beacon ", Own = "Waypoint 1 ";
        if (!contains(Beacon) || !contains(WaypointList))
        {
            Check("Waypoints and home beacon", 362, "a waypoint can be set", () => throw new FeatureMissingException("This build has no waypoints or no home beacon."));
            return;
        }
        double away;
        using (var game = OpenCopy("waypoints", 100))
        {
            var aim = new Aim(game);
            var start = game.Position();
            Check("The scanner names the ground", 356, "\"This world has no ore.\"", () =>
            {
                RequireFeature(contains(Scanner), "This build has no scanner.");
                Scan(game, "This world has no ore.");
                return OneLine(game.Sidebar);
            });
            Check("A waypoint can be set", 362, "the list shows 1 of 16", () =>
            {
                game.Press(Key.M);
                game.UntilText("Waypoints 0/16");
                game.Press(Key.N);
                game.UntilText("Name this waypoint");
                game.Press(Key.Enter);
                game.UntilText("Waypoint 1 set here.");
                game.UntilText("Waypoints 1/16");
                return "1 of 16";
            });
            CloseList(game);
            Check("The home beacon appears on the way", 357, "distance within 3 m of the F1 position, direction behind", () =>
            {
                // It stays hidden below 64 m. A little more keeps it visible after Continue.
                WalkAround(game, aim, () => MenuText.NumberAfter(game.Sidebar, Home) >= 70);
                RequireDistance(game, Home, start);
                Require(MenuText.LineBelow(game.Sidebar, Home).EndsWith("behind", StringComparison.Ordinal), OneLine(game.Sidebar));
                return OneLine(game.Sidebar);
            });
            Check("The chosen waypoint shows the way", 362, "distance within 3 m of the F1 position, ahead after half a turn", () =>
            {
                RequireDistance(game, Own, start);
                aim.To((Math.PI, -.2));
                game.Until(() => MenuText.LineBelow(game.Sidebar, Own).EndsWith("ahead", StringComparison.Ordinal), "the way ahead");
                return OneLine(game.Sidebar);
            });
            report.AddPicture("waypoint", "The way back, with home beacon and waypoint", game.Capture());
            away = MenuText.Distance(start, game.Position());
            game.Press(Key.F10);
            game.ExpectExit();
        }
        using (var game = OpenSaved("waypoints"))
        {
            Check("The home beacon returns after Continue", 357, "same distance within 5 m", () =>
            {
                game.UntilText(Home, 8);
                var distance = MenuText.NumberAfter(game.Sidebar, Home);
                Require(distance is { } seen && Math.Abs(seen - away) <= 5, Invariant($"{distance:0} m instead of {away:F1} m"));
                return Invariant($"{distance:0} m, {away:F1} m before");
            });
            Check("The waypoint is saved and can be deleted", 362, "after Continue still shown at the same distance within 5 m, then 0 of 16", () =>
            {
                game.Press(Key.M);
                game.UntilText("Waypoints 1/16");
                game.Select(Own);
                var row = MenuText.Selected(game.Sidebar)!;
                Require(row.EndsWith("· shown", StringComparison.Ordinal) && MenuText.NumberAfter(row, "Waypoint 1 · ") is { } seen &&
                    Math.Abs(seen - away) <= 5, Invariant($"\"{row}\", {away:F1} m before"));
                game.Press(Key.X);
                game.UntilText("> Cancel");
                game.Press(Key.Right);
                game.UntilText("> Delete");
                game.Press(Key.Enter);
                game.UntilText("Waypoint 1 deleted.");
                game.UntilText("Waypoints 0/16");
                return $"{row}, then deleted";
            });
            CloseList(game);
            game.Close();
        }

        static void CloseList(IGame game)
        {
            if (!game.Sidebar.StartsWith("Waypoints ", StringComparison.Ordinal))
                return;
            game.Press(Key.M);
            game.Until(() => !game.Sidebar.StartsWith("Waypoints ", StringComparison.Ordinal), "the closed list");
        }

        // Trees and rocks can be in the way.
        static void WalkAround(IGame game, Aim aim, Func<bool> arrived)
        {
            for (var obstacle = 0; obstacle < 6; obstacle++)
            {
                var (from, polls, blocked) = (game.Position(), 0, false);
                game.HoldUntil(Key.W, () =>
                {
                    if (arrived())
                        return true;
                    if (++polls % 40 != 0)
                        return false;
                    var now = game.Position();
                    blocked = MenuText.Distance(from, now) < 1;
                    from = now;
                    return blocked;
                }, 35);
                if (!blocked)
                    return;
                aim.To((.9, -.2));
                game.Hold(Key.W, 1.5);
                aim.To((0, -.2));
            }
        }

        static void RequireDistance(IGame game, string name, (double X, double Y, double Z) place)
        {
            var walked = MenuText.Distance(place, game.Position());
            Require(MenuText.NumberAfter(game.Sidebar, name) is { } shown && Math.Abs(shown - walked) <= 3,
                Invariant($"{walked:F1} m away, panel \"{OneLine(game.Sidebar)}\""));
        }
    }

    private void Power()
    {
        // Prices: generator 12 ore, smelter 16, cable 1. Eight remain for the smelter.
        const int Ore = 37, OreLeft = 8, Coal = 4;
        const string Generator = "Coal generator", Smelter = "Smelter", Working = "Uses 1.0 of 1.0 kW";
        if (!contains(PowerSupply))
        {
            Check("Power supply", 373, "devices can be built", () => throw new FeatureMissingException("This build has no power supply."));
            return;
        }
        (double Yaw, double Pitch) generator = default, smelter = default;
        (double Ore, double Metal, double Progress)? before = null;
        var built = false;
        using (var game = OpenCopy("power", 100))
        {
            var aim = new Aim(game);
            Check("Generator and smelter can be built", 373, "both are placed and show their state", () =>
            {
                EquipTool(game);
                game.Command($"give ore {Ore}", $"Granted {Ore} ore.");
                game.Command($"give coal {Coal}", $"Granted {Coal} coal.");
                game.Press(Key.B);
                game.UntilText("Build · ");
                game.Press(Key.Tab);
                game.UntilText("Snap off");
                generator = Build(game, aim, Key.Digit3, "coal generator", 0);
                smelter = Build(game, aim, Key.Digit5, "smelter", .55);
                game.Press(Key.B);
                generator = aim.Find(Generator, generator);
                smelter = aim.Find(Smelter, smelter);
                built = true;
                return OneLine(game.Sidebar);
            });
            if (!built)
            {
                game.Close();
                return;
            }
            Check("A cable connects both", 373, "\"Cable connected.\"", () =>
            {
                game.Press(Key.B);
                game.UntilText("Build · ");
                aim.To(generator);
                game.Wait(100);
                game.Press(Key.C);
                game.UntilText("Cable from the coal generator");
                aim.To(smelter);
                game.Wait(100);
                game.Press(Key.C);
                game.UntilText("Cable connected.");
                return "connected";
            });
            if (game.Sidebar.StartsWith("Build · ", StringComparison.Ordinal))
                game.Press(Key.B);
            Check("A smelter without coal reports the shortage", 373, "\"POWER SHORTAGE: 1.0 kW missing\"", () =>
            {
                game.UntilText(Smelter);
                game.Press(Key.U);
                game.UntilText($"Added {OreLeft} ore.");
                game.UntilText("POWER SHORTAGE: 1.0 kW missing");
                return "reported";
            });
            Check("Coal starts the supply", 373, "the smelter uses 1.0 kW and makes progress", () =>
            {
                aim.To(generator);
                game.UntilText(Generator);
                game.Press(Key.U);
                game.UntilText($"Added {Coal} coal.");
                aim.To(smelter);
                game.UntilText(Working);
                game.Until(() => MenuText.NumberAfter(game.Sidebar, "next ") >= 2, "progress of at least 2 %", 6);
                return OneLine(game.Sidebar);
            });
            before = MenuText.Smelter(game.Sidebar);
            game.Press(Key.F1);
            report.AddPicture("power-smelter", "A running smelter and its panel", game.Capture());
            // Above and left of the devices, so that no panel appears and none covers them.
            aim.To((generator.Yaw - .12, generator.Pitch + .35));
            game.Wait(300);
            report.AddPicture("power", "Generator, cable and smelter", game.CaptureView());
            game.Press(Key.F10);
            game.ExpectExit();
        }
        using (var game = OpenSaved("power"))
        {
            Check("The supply runs on after Continue", 373, "same place, working, no ore or metal lost or added, progress kept", () =>
            {
                new Aim(game).Find(Smelter, smelter);
                game.UntilText(Working);
                // Two ore become one metal, also when that happens during the check.
                Require(before is { } old && MenuText.Smelter(game.Sidebar) is { } now && old.Ore + 2 * old.Metal == OreLeft &&
                    now.Ore + 2 * now.Metal == OreLeft && 100 * now.Metal + now.Progress >= 100 * old.Metal + old.Progress,
                    $"{before} became \"{OneLine(game.Sidebar)}\"");
                return OneLine(game.Sidebar);
            });
            game.Close();
        }
    }

    private static void EquipTool(IGame game)
    {
        game.Press(Key.I);
        game.UntilText("Inventory · Carried");
        for (var row = 0; row < 8 && !game.Sidebar.Contains("> Tool ×", StringComparison.Ordinal); row++)
            game.Press(Key.Down);
        game.UntilText("> Tool ×");
        game.Press(Key.E);
        game.UntilText("Put on: Tool ×1.");
        game.Press(Key.I);
        game.Until(() => !game.Sidebar.Contains("Inventory", StringComparison.Ordinal), "the closed inventory");
    }

    /// <summary>Places a device at the lowest free spot 3 m along the view, so uneven ground does not matter.</summary>
    private static (double Yaw, double Pitch) Build(IGame game, Aim aim, Key key, string name, double yaw)
    {
        const string Valid = "Placement valid.";
        game.Press(key);
        game.UntilText($"Build · {name}");
        for (var pitch = -.6; pitch < .2; pitch += .05)
        {
            aim.To((yaw, pitch));
            game.Wait(120);
            for (var attempt = 0; attempt < 3 && game.Sidebar.Contains(Valid, StringComparison.Ordinal); attempt++)
            {
                game.Press(Key.E);
                // The new block then occupies the place.
                if (game.TryUntil(() => !game.Sidebar.Contains(Valid, StringComparison.Ordinal), 1))
                    return aim.View;
            }
        }
        throw new CheckFailedException($"No free place for the {name}. Panel: \"{OneLine(game.Sidebar)}\"");
    }

    private static void Scan(IGame game, string expected)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            game.Press(Key.F);
            // The scan waits while the ground still loads.
            if (game.TryUntil(() => game.Sidebar.Contains(expected, StringComparison.Ordinal), 1.5))
                return;
        }
        throw new CheckFailedException($"Expected \"{expected}\". Panel: \"{OneLine(game.Sidebar)}\"");
    }

    private void Ground()
    {
        Show("detail", "detail", "Plants, textured rocks and scree at close range", []);
        var gravelKnown = contains(GravelOption);
        var pictures = new List<Picture>();
        if (gravelKnown)
        {
            // Unlike "detail", this view shows ochre stone all over the foreground.
            pictures.Add(Show("open-valley", "ground", "The ground with its ordinary texture", []));
            pictures.Add(Show("open-valley", "ground-gravel", "The same place with the gravel option", new() { [GravelOption] = "1" }));
        }
        Check("The gravel option changes the ground", 348, Invariant($"ground changes by at least {MinimumGravelChange:0} of 255"), () =>
        {
            RequireFeature(gravelKnown, "This build has no gravel option.");
            var change = pictures[0].Difference(pictures[1], GroundArea);
            Require(change >= MinimumGravelChange, Invariant($"change {change:F1}"));
            return Invariant($"change {change:F1}");
        });
    }

    private void PropShadows()
    {
        const string shown = "Shadows of trees and rocks are drawn", counted = "Trees and rocks around the player cast shadows";
        var limit = Invariant($"at least {MinimumShadowShare:0%} more of the ground is darker by {ShadowLevels:0} of 255");
        if (!contains(ShadowOption))
        {
            Check(shown, 44, limit, () => throw new FeatureMissingException("This build has no shadows of trees and rocks."));
            return;
        }
        var without = Show("open-valley", "shadows-off", "Trees and rocks without shadows, the default", []);
        var with = Show("open-valley-shadows", "shadows-on", "The same place with shadows of trees and rocks", new() { [DrawPeakOption] = "1" });
        Check(shown, 44, limit, () =>
        {
            var share = with.Darkened(without, ShadowArea, ShadowLevels);
            Require(share >= MinimumShadowShare, Invariant($"{share:0.0%} darker"));
            return Invariant($"{share:0.0%} darker");
        });
        Check(counted, 44, "at least one prop in the shadow maps", () =>
        {
            var props = MenuText.PeakPropShadows(File.ReadAllText(GameLog));
            Require(props is > 0, "none");
            return Invariant($"at most {props:0} in one frame");
        });
    }

    // Backwards from this view the way leads into a prop after about 9 m. A solid one pushes the player a metre aside.
    private void SolidTrees()
    {
        const string option = "WYU_SOLID_PROPS", standard = "SolidUnlessOff";
        const double free = .4, pushed = .6;
        Check("Trees and rocks stop the player", 380, Invariant($"at least {pushed} m aside, switched off at most {free} m"), () =>
        {
            RequireFeature(contains(standard), "Trees and rocks are not solid by default in this build.");
            var (open, solid) = (Aside(new() { [option] = "off" }), Aside([]));
            var seen = Invariant($"{solid:F1} m aside, switched off {open:F1} m");
            Require(solid >= pushed && open <= free, seen);
            return seen;
        });

        double Aside(Dictionary<string, string> environment)
        {
            using var game = start(["--scene-view", "sky-noon"], environment);
            game.EnterWorld();
            var from = game.Position();
            game.Hold(Key.S, 1.5);
            var towards = game.Position();
            game.Hold(Key.S, 3.5);
            var end = game.Position();
            game.Close();
            Require(MenuText.Distance(from, end) >= 12, Invariant($"walked only {MenuText.Distance(from, end):F1} m"));
            return MenuText.Aside(from, towards, end);
        }
    }

    private Picture Show(string view, string name, string shows, Dictionary<string, string> environment)
    {
        using var game = start(["--scene-view", view], environment);
        game.UntilText("F3 console", 60);
        var picture = game.CaptureView();
        report.AddPicture(name, shows, picture);
        game.Close();
        return picture;
    }

    /// <summary>One picture and the frame times of each view whose clock stands still. Two builds can be compared by them.</summary>
    private void FixedViewpoints()
    {
        string[] views = ["cave-mouth", "gorge", "forest-floor", "lake", "coast", "snow-night", "base-night", "orbit", "orbit-horizon"];
        Directory.CreateDirectory(data);
        foreach (var view in views)
            Check($"Fixed viewpoint {view}", 504, Invariant($"a scene that is not blank and {FrameTimes.FewestFrames} measured frames. The times have no limit"), () =>
            {
                RequireFeature(contains("orbit-horizon"), "This build has no fixed viewpoints.");
                var table = Path.Combine(data, $"frames-{view}.csv");
                // An interrupted run starts again with the same names.
                File.Delete(table);
                using var game = start(["--scene-view", view], new() { ["WYU_DIAG_GPU"] = table });
                if (view.StartsWith("orbit", StringComparison.Ordinal))
                {
                    game.UntilText("Flight: Orbit", 90);
                    game.Until(() => !game.Sidebar.Contains("Flight:", StringComparison.Ordinal), "the held orbit", 30);
                }
                else
                    game.UntilText("F3 console", 60);
                // The wait for the notice also lets plants, distant hills and clouds settle.
                var picture = game.CaptureView();
                report.AddPicture(view, $"Fixed viewpoint {view}, {picture.Width}x{picture.Height}", picture);
                game.Wait(FrameTimes.Seconds * 1000 + 500);
                game.Close();
                var times = FrameTimes.Read(File.ReadLines(table));
                var (mean, deviation) = picture.Brightness(new(.3, .1, .95, .95));
                var seen = Invariant($"GPU median {times.Median:F2} ms, p95 {times.High:F2} ms, {times.PerSecond:F0} pictures per second, {times.Frames} frames, brightness {mean:F0} ± {deviation:F1}");
                Require(deviation >= 1 && times.Frames >= FrameTimes.FewestFrames, seen);
                return seen;
            });
    }

    /// <summary>Records one result. A failed check does not stop the run: what follows restores its own menu state or fails too.</summary>
    private void Check(string name, int change, string limit, Func<string> check)
    {
        try { report.Add(new(_run, name, change, Outcome.Passed, limit, check())); }
        catch (FeatureMissingException missing) { report.Add(new(_run, name, change, Outcome.NotRun, limit, missing.Message)); }
        catch (CheckFailedException failure) { report.Add(new(_run, name, change, Outcome.Failed, limit, failure.Message)); }
    }

    private static void Require(bool condition, string observed)
    {
        if (!condition)
            throw new CheckFailedException(observed);
    }

    private static void RequireFeature(bool condition, string message)
    {
        if (!condition)
            throw new FeatureMissingException(message);
    }

    // This mode keeps worlds and settings in its own folder. Its sound is muted by the settings.
    private IGame Open(string root) => start(["--spatial-audio-preview", root], []);

    private IGame OpenCopy(string name, int brightness, bool clouds = false)
    {
        var copy = Path.Combine(data, name);
        StartFresh(copy);
        var source = Path.Combine(Worlds, "worlds");
        if (!Directory.Exists(source))
            throw new CheckFailedException("The menu run did not leave a saved world.");
        WorldFolder.Copy(source, Path.Combine(copy, "worlds"));
        WriteSettings(copy, brightness, clouds);
        return OpenSaved(name);
    }

    private IGame OpenSaved(string name)
    {
        var game = Open(Path.Combine(data, name));
        try
        {
            SelectSavedWorld(game);
            game.Press(Key.Enter);
            game.EnterWorld();
            return game;
        }
        catch
        {
            game.Dispose();
            throw;
        }
    }

    private static void SelectSavedWorld(IGame game)
    {
        game.UntilText("Free Test World", 30);
        game.Select("Continue ");
        game.UntilText("Checkpoint generation", 10);
    }

    private static void OpenPauseMenu(IGame game)
    {
        game.Press(Key.Escape);
        game.UntilText("WYU paused");
    }

    private static void ShowTestActions(IGame game)
    {
        game.Press(Key.F2);
        game.UntilText("Free Test World | ");
    }

    private static void ChooseTestAction(IGame game, string action)
    {
        game.Select(action);
        game.Press(Key.Enter);
        game.Wait(500);
    }

    private static double Radius(IGame game) => MenuText.Distance(game.Position(), default);

    private static string SettingsFile(string root) => Path.Combine(root, "settings", "settings.json");

    private static void StartFresh(string root)
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
        WriteSettings(root, 100);
    }

    private static void WriteSettings(string root, int brightness, bool clouds = false)
    {
        var file = SettingsFile(root);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(new { version = 1, sizeIndex = 0, sensitivity = 100, invertVertical = false, muted = true, brightness, clouds = clouds ? "High" : "Off" }));
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
