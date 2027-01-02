using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Composes every kind of screen before the player sees it. The first drawing of a screen compiles its code, which
/// takes far longer than a frame has for the interface.</summary>
internal static class InterfaceWarmUp
{
    // The runtime replaces quickly compiled code after 30 calls.
    private const int Rounds = 32;

    /// <summary>Works on its own composer, so it may run beside the game.</summary>
    internal static void Run(InterfaceArt art)
    {
        // Both layouts.
        InterfacePage[] pages = [InterfacePage.Fit(1280, 720), InterfacePage.Fit(960, 540)];
        var composer = new InterfaceComposer(art);
        InterfaceContent[] screens = [.. Screens(pages[0])];
        for (var round = 0; round < Rounds; round++)
            foreach (var screen in screens)
            {
                var page = pages[round % pages.Length];
                composer.Compose(screen, page);
                // Most pictures differ from the last one only in the compass.
                if (screen.Compass.IsVisible)
                    composer.Compose(screen with { Compass = screen.Compass with { Heading = 41 + round } }, page);
            }
    }

    /// <summary>The screens in the order in which a player usually meets them.</summary>
    internal static IEnumerable<InterfaceContent> Screens(InterfacePage page)
    {
        yield return new(Menu: StartSpecimen.Show(StartSpecimen.List(StartSpecimen.Worlds(3)), null, page));
        yield return new(Loading: new("Far Horizon", "Shaping the ground") { Seed = 42 });
        var compass = new CompassState(40, 1, new("Home beacon", 312, 4, -24), new("Waypoint", 86, 41, 12));
        var diagnostics = new PerformanceState("Seed 42 / gen 7\nFrame 9.1 ms / Ready", new(TimeSpan.FromMilliseconds(.1), TimeSpan.FromMilliseconds(.3)));
        foreach (var state in Displays())
        {
            var display = new HudDisplay();
            display.Update(state, HudMode.Always, reducedMotion: true, 1);
            // A gain shows only after a change.
            var frame = display.Update(state with { Carried = new(5, 3, 12) }, HudMode.Always, reducedMotion: true, 2);
            yield return new(Performance: diagnostics, Compass: compass, Hud: frame);
            yield return new(Reticle: true, Compass: compass, Hud: frame);
        }
        foreach (var leg in Enum.GetValues<FlightLeg>())
            yield return new(Performance: diagnostics, Instruments: new FlightReadings(leg, 161.2, 42.4));
        yield return new(Menu: new Menu().Show(PausePages.PausePage(new()), page));
        // Typing, a question and two lists beside each other have code of their own.
        foreach (var (_, state) in MenuSpecimen.States())
            yield return new(Menu: state);
        yield return new(Menu: new Menu().Show(new("pack", "Pack")
        {
            Heading = new("CARRIED", "2 of 20"), Items = [new MenuButton("ore", "Ore") { Value = "30", Columns = ["9.0 kg", "3.0 l"] }, new MenuButton("tool", "Tool") { Value = "1" }],
            Beside = new(new("CHEST", "1 of 20") { IsWarning = true }) { Items = [new MenuButton("metal", "Metal") { Value = "6" }] },
            Slots = [new("worn", "Coat") { Icon = Icon.Warmth }, new("free", "Back")], Gauges = [new("WEIGHT", "20 / 30 kg", .66f, .8f)],
            Actions = [new("move", "Move"), new MenuAmount("amount", "Amount", 3, 30)],
        }, page));
        yield return new(Sidebar: "WYU\n\nWorkbench\n> Dig module");
        yield return new(Console: new("help", 4, 4, ["> help", "Ready"]));
    }

    private static IEnumerable<HudState> Displays()
    {
        HudAction[] use = [new(HudActionKind.Use, "U", "use"), new(HudActionKind.Take, "Shift+U", "take")];
        var notices = new HudNotices();
        notices.Raise("World saved.", HudTopic.Save, HudSeverity.Hint, 1);
        notices.Raise("Power shortage.\nRefuel a generator.", HudTopic.Power, HudSeverity.Warning, 1);
        var calm = new HudState("Far Horizon", new(new(80, HudLevel.Warning, HudTrend.Falling), new(-60, HudLevel.Warning, HudTrend.Falling), new(40, HudLevel.Notable), HudHarm.Cold, -12),
            Tool: new(HudToolKind.Dig, 3, "basalt"), Load: new(34_200, 30_000, 31_000, 40_000, HudLevel.Warning), Carried: new(4, 2, 9),
            Notices: notices.Read(1), Latest: notices.Latest(1));
        yield return calm with { Target = new(HudTargetKind.Ground, "Slate", new(use)) };
        yield return calm with { Target = new(HudTargetKind.Device, "Battery", new(use), "Stored 2.0 kWh", new(new([new("STORED", "2.0/8.0 kWh", .25f), new("USED", "1.0 kW", .5f)]), "Working")) };
        yield return calm with { Guide = new(HudGuideKind.Swimming, new(use)), Hold = new(HudHoldKind.Overload, "Movement held by carried load", "I inventory") };
        yield return calm with { Hold = new(HudHoldKind.Loading, "Loading planet terrain", "Far Horizon") };
        yield return calm with
        {
            Build = new("wall", 0, new([new("stone", 12, 4)]), Snap: true, Ready: false, "Carry the stone required by the block.", null,
                new([new(Icon.Block, "1", "wall", 2)]), new(use)),
        };
    }
}
