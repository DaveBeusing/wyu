using System.Diagnostics;
using System.Reflection;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class ComposerTests
{
    private static readonly InterfacePage Page = InterfacePage.Fit(1920, 1080);
    private static readonly CompassState Compass = new(40, 1, new("Home beacon", 312, 4, -24), new("Waypoint", 86, 41, 12));

    internal static IEnumerable<(string Name, InterfaceContent Content)> Examples()
    {
        var walking = new InterfaceContent(Reticle: true, Compass: Compass, Hud: HudViewTests.Frames().Single(frame => frame.Name == "cold").Frame);
        yield return ("walking", walking);
        yield return ("diagnostics", walking with { Performance = new("Seed 42 / gen 7\n96 regions / LOD 1/2 40/56\nFrame 9.1 ms / Ready\nX 1.0 Y 2.0 Z 3.0 / origin 4") });
        yield return ("menu", walking with { Hud = null, Sidebar = "Paused\n\n> Resume\n  Controls\n  Save\n  Save and leave\n\nUp / Down / Enter\nEsc to resume" });
        yield return ("full", walking with { Hud = HudViewTests.Frames().Single(frame => frame.Name == "longest").Frame });
        yield return ("loading", new(Hud: HudViewTests.Frames().Single(frame => frame.Name == "loading").Frame));
        yield return ("paused", walking with { Menu = new Menu().Show(PausePages.PausePage(new() { LastSave = "2027-01-01 20:15", Unsaved = "12 minutes of play" }), Page) });
        yield return ("opening", walking with { Loading = new("Summit Sea", "Shaping the ground") { Seed = 7919 } });
        yield return ("orbit", new(Instruments: new FlightReadings(FlightLeg.Orbit, 161.2, 42.4)));
    }

    internal static void OnlyVisiblePartsAreDrawn()
    {
        var composer = new InterfaceComposer(Pictures.ReadArt());
        Check(composer.Compose(default, Page) && composer.List is null, "An empty interface has a list");
        Check(!composer.Compose(default, Page), "An empty interface is drawn twice");
        Check(composer.Compose(new(Sidebar: "Health 80"), Page) && composer.List is not null, "The text is missing");
        var text = composer.List;
        Check(!composer.Compose(new(Sidebar: "Health 80"), Page) && ReferenceEquals(text, composer.List), "The same content builds another list");
        Check(composer.Compose(new(Sidebar: "Health 80"), InterfacePage.Fit(1280, 720)) && !ReferenceEquals(text, composer.List), "A new size keeps the old list");
        // The console covers everything, and closing it brings everything back.
        var all = new InterfaceContent("Health 80", new("Frame 9.1 ms"), Reticle: true, Compass: Compass);
        composer.Compose(all, Page);
        var count = composer.List!.Count;
        composer.Compose(all with { Console = new("", 0, 0, ["Ready"]) }, Page);
        var console = composer.List!.Count;
        composer.Compose(new(Console: new("", 0, 0, ["Ready"])), Page);
        Check(composer.List!.Count == console, "Something stays beside the console");
        // So does a page of a menu. Under the console it waits.
        var paused = new Menu().Show(PausePages.PausePage(new()), Page);
        composer.Compose(all with { Menu = paused }, Page);
        var menu = composer.List!.Count;
        composer.Compose(new(Menu: paused), Page);
        Check(composer.List!.Count == menu && menu != count, "Something stays beside the menu");
        composer.Compose(all with { Menu = paused, Console = new("", 0, 0, ["Ready"]) }, Page);
        Check(composer.List!.Count == console, "The menu covers the console");
        composer.Compose(all, Page);
        Check(composer.List!.Count == count, "The interface is incomplete after the console");
        // Diagnostics cover the place of the compass only on a small page.
        var small = InterfacePage.Fit(960, 540);
        composer.Compose(all, small);
        var crowded = composer.List!.Count;
        composer.Compose(all with { Compass = default }, small);
        Check(composer.List!.Count == crowded, "The diagnostics cover the compass");
        // The display on foot has its own reticle.
        var hud = new InterfaceContent(Hud: HudViewTests.Frames().First().Frame);
        composer.Compose(hud, Page);
        count = composer.List!.Count;
        composer.Compose(hud with { Reticle = true }, Page);
        Check(composer.List!.Count == count, "Two reticles are visible");
        composer.Compose(default, Page);
        Check(composer.List is null, "The interface stays after its last part is gone");
    }

    internal static void DiagnosticsStayBehindTheWordsOfTheGame()
    {
        const int width = 960, height = 540;
        var page = InterfacePage.Fit(width, height);
        var composer = new InterfaceComposer(Pictures.ReadArt());
        var facts = PerformanceTests.Examples().Single(example => example.Name == "performance-longest").State;
        foreach (var game in new InterfaceContent[] { new(Hud: HudViewTests.Frames().Single(frame => frame.Name == "longest").Frame), new(Instruments: new FlightReadings(FlightLeg.Orbit, 161.2, 42.4)) })
        {
            var (alone, both) = (Draw(game), Draw(game with { Performance = facts }));
            var (bright, lost) = (0, 0);
            for (var at = 0; at < alone.Length; at += 4)
                if (Math.Min(alone[at], Math.Min(alone[at + 1], alone[at + 2])) > 200)
                {
                    bright++;
                    if (Math.Min(both[at], Math.Min(both[at + 1], both[at + 2])) <= 180)
                        lost++;
                }
            Check(bright > 500 && lost == 0, $"The diagnostics cover {lost} of {bright} bright points");
        }

        byte[] Draw(InterfaceContent content)
        {
            composer.Compose(content, page);
            var pixels = new byte[width * height * 4];
            InterfaceRasterizer.Draw(composer.List!, pixels, width, height);
            return pixels;
        }
    }

    /// <summary>A part that stays the same is not set again. The picture must not show a difference.</summary>
    internal static void KeptPartsLookLikeNewOnes()
    {
        var pages = new[] { InterfacePage.Fit(960, 540), InterfacePage.Fit(960, 540, 1, 1, highContrast: true), InterfacePage.Fit(1280, 720) };
        var kept = new InterfaceComposer(Pictures.ReadArt());
        foreach (var (name, content) in Examples().Concat(Examples().Reverse()))
            foreach (var page in pages)
                foreach (var heading in new[] { 40, 220 })
                {
                    var state = content.Compass.IsVisible ? content with { Compass = content.Compass with { Heading = heading } } : content;
                    var fresh = new InterfaceComposer(Pictures.ReadArt());
                    kept.Compose(state, page);
                    fresh.Compose(state, page);
                    Check(Draw(kept, page).AsSpan().SequenceEqual(Draw(fresh, page)), $"{name} keeps an old part at {page}");
                }

        static byte[] Draw(InterfaceComposer composer, InterfacePage page)
        {
            var (width, height) = ((int)MathF.Round(page.Width * page.Scale), (int)MathF.Round(page.Height * page.Scale));
            var pixels = new byte[width * height * 4];
            InterfaceRasterizer.Draw(composer.List!, pixels, width, height);
            return pixels;
        }
    }

    internal static void EveryKindOfScreenIsPrepared()
    {
        InterfaceContent[] screens = [.. InterfaceWarmUp.Screens(Page)];
        foreach (var part in typeof(InterfaceContent).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(part => part.CanWrite))
            Check(screens.Any(screen => !Equals(part.GetValue(screen), part.GetValue(default(InterfaceContent)))), $"Nothing prepares {part.Name}");
        foreach (var mode in Enum.GetValues<MenuMode>())
            Check(screens.Any(screen => screen.Menu?.Mode == mode), $"Nothing prepares a menu in the mode {mode}");
        Check(screens.Any(static screen => screen.Menu?.Page.Beside is not null), "Nothing prepares two lists beside each other");
        InterfaceWarmUp.Run(Pictures.ReadArt());
    }

    internal static void InstrumentsStayUntilTheNextScreen()
    {
        var flight = new InterfaceContent(Reticle: true, Instruments: new FlightReadings(FlightLeg.FinalApproach, 0, 0));
        var display = HudViewTests.Frames().First().Frame;
        Check(InterfaceScreens.Latest(flight) == flight, "The instruments vanish before the next screen is there");
        Check(InterfaceScreens.Latest(flight with { Compass = Compass }) == flight, "The compass stands beside the instruments");
        var foot = flight with { Compass = Compass, Hud = display };
        Check(InterfaceScreens.Latest(foot) == foot with { Instruments = default }, "The instruments stay beside the display on foot");
        var menu = flight with { Sidebar = "WYU paused" };
        Check(InterfaceScreens.Latest(menu) == menu with { Instruments = default }, "The instruments stay beside a menu");
        var walking = foot with { Instruments = default };
        Check(InterfaceScreens.Latest(walking) == walking, "The display on foot changes without a vehicle");
        // Everything that stays visible while a screen is missing. Counting it would hide the gap.
        var gap = new InterfaceContent("", new("Frame 9.1 ms"), Reticle: true, Compass: Compass);
        Check(!InterfaceScreens.HasScreen(gap), "Diagnostics count as a screen");
        foreach (var screen in new[] { gap with { Hud = display }, gap with { Instruments = flight.Instruments }, gap with { Sidebar = "WYU paused" },
            gap with { Loading = new("Summit Sea", "Shaping the ground") }, gap with { Console = new("", 0, 0, ["Ready"]) },
            gap with { Menu = new Menu().Show(PausePages.PausePage(new()), Page) } })
            Check(InterfaceScreens.HasScreen(screen), "A screen does not count");
    }

    internal static void LongTextFitsBelowTheCompass()
    {
        var text = string.Join('\n', Enumerable.Range(1, 30).Select(line => $"Line {line} of a long menu | with two parts"));
        foreach (var page in new[] { InterfacePage.Fit(960, 540), Page })
        {
            var view = new SidebarView(new ViewTests.WideMeasure());
            view.Update(new("Health 80", BelowCompass: true), page);
            var common = view.Marks[0].Box.Intersect(CompassView.Area(page));
            Check(common.Width <= 0 || common.Height <= 0, "The text covers the compass");
            view.Update(new(text), page);
            Check(page.Content.Contains(view.Marks[0].Box) && view.Mirror == text, "A long text leaves the page");
        }
    }

    /// <summary>Time of the first drawing of each screen. Only a fresh process with the settings of the game shows it:
    /// DOTNET_TieredCompilation=1, DOTNET_TC_QuickJitForLoops=0 and DOTNET_TC_CallCountingDelayMs=0.</summary>
    internal static void MeasureStart(bool warm)
    {
        var art = Pictures.ReadArt();
        var started = Stopwatch.GetTimestamp();
        if (warm)
            InterfaceWarmUp.Run(art);
        var preparation = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var examples = Examples().ToArray();
        var composer = new InterfaceComposer(art);
        foreach (var (name, content) in examples)
        {
            started = Stopwatch.GetTimestamp();
            composer.Compose(content, Page);
            Console.WriteLine(FormattableString.Invariant($"{name}: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F2} ms"));
        }
        Console.WriteLine(FormattableString.Invariant($"INTERFACE START warm={warm} preparation={preparation:F0}ms"));
    }

    /// <summary>Time for a full display while the player turns, so the compass changes in every frame, and while the player walks with
    /// diagnostics, so the place in their text changes too.</summary>
    internal static void Measure()
    {
        var page = InterfacePage.Fit(1440, 810, 1.5f);
        var display = new InterfaceContent(null, new("Seed 42\nFrame 9.1 ms\nX 1.0 Y 2.0 Z 3.0"), Compass: Compass,
            Hud: HudViewTests.Frames().Single(frame => frame.Name == "longest").Frame);
        Measure("turning", Page, round => display with { Compass = Compass with { Heading = round * 0.37 % 360 } });
        Measure("walking", page, round => display with
        {
            Compass = Compass with { Heading = round * 0.37 % 360 },
            Performance = new(FormattableString.Invariant($"Test World | Far Horizon\nBuild 0.1.1+73fde1f3576581bb83e2081bac0435f12dcb26e5\nF2 test actions\nSeed 18 / gen 1\n8 regions / LOD 1/2 64/0\nCPU 184.2 / GPU 64.0 MiB\n") +
                FormattableString.Invariant($"Frame 15.0 ms / Clear\nX {98 + round * .1:F1} Y 4097.0 Z 199.7 / origin 2\nRegional weather · fog 0% at 60 m · clock 06:47\nAir 25 °C\n") +
                "Aurora world schedule + cloud sky requested (full light) + tree cutouts requested + terrain fog requested | foreground optics admitted (terrain fog coverage may be partial) | " +
                FormattableString.Invariant($"ReadyRasterForeground | reason=AdmittedRasterSamples | last observed frame={278 + round} drawFence={501 + round} (advancing)")),
        });
    }

    private static void Measure(string name, InterfacePage page, Func<int, InterfaceContent> show)
    {
        var composer = new InterfaceComposer(Pictures.ReadArt());
        var times = new double[4_000];
        for (var round = -1_000; round < times.Length; round++)
        {
            var state = show(round + 1_000);
            var started = Stopwatch.GetTimestamp();
            composer.Compose(state, page);
            if (round >= 0)
                times[round] = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
        }
        var last = show(0);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        composer.Compose(last, page);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Array.Sort(times);
        Console.WriteLine(FormattableString.Invariant(
            $"INTERFACE COMPOSE {name} quads={composer.List!.Count} median={times[times.Length / 2]:F1}us p99={times[times.Length * 99 / 100]:F1}us allocated={allocated}B"));
    }
}
