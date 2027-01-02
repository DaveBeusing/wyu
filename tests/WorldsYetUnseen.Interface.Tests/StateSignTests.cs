using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>Color is never the only sign of a state. Every pair of states still differs when all colors are taken away.</summary>
internal static class StateSignTests
{
    private static readonly InterfacePage[] Rooms = [InterfacePage.Fit(1920, 1080), InterfacePage.Fit(960, 540)];

    internal static void MenusNeedNoColor()
    {
        var page = new MenuPage("states", "States")
        {
            Tabs = [new("first", "FIRST"), new("second", "SECOND")], ActiveTab = "first", Heading = new("PACK", "3 of 20"),
            Items = [new MenuButton("row", "Basalt"), new MenuButton("other", "Ochre stone")], Beside = new(new("CHEST")) { Items = [new MenuButton("stored", "Metal")] },
            Slots = [new("worn", "Coat") { Icon = Icon.Warmth }, new("free", "Back")], Gauges = [new("WEIGHT", "20 / 30 kg", 0.66f, 0.66f)], Actions = [new("use", "Use"), new("drop", "Drop")],
        };
        MenuPage Row(MenuControl control) => page with { Items = [control, page.Items[1]] };
        var still = new MenuState(page) { Region = MenuRegion.Actions, Focus = 1, Selection = 1 };

        Differ("a row", Menu(still), Menu(still with { Region = MenuRegion.Items, Focus = 0, Selection = 0 }), Menu(still with { Selection = 0 }), Menu(still with { Hover = new(MenuSpot.Item, 0) }),
            Menu(still with { Page = Row(new MenuButton("row", "Basalt") { Unavailable = "No." }) }), Menu(still with { Page = Row(new MenuButton("row", "Basalt") { Error = "No." }) }));
        foreach (var beside in new[] { false, true })
            Differ("a row of the second list", Menu(still with { BesideInUse = beside }), Menu(still with { BesideInUse = true, Region = MenuRegion.Beside, Source = MenuRegion.Beside, Focus = 0, Selection = 0 }),
                Menu(still with { BesideInUse = true, Source = MenuRegion.Beside, Selection = 0 }), Menu(still with { BesideInUse = true, Hover = new(MenuSpot.Beside, 0) }));
        for (var slot = 0; slot < page.Slots.Count; slot++)
            Differ($"slot {slot}", Menu(still), Menu(still with { Region = MenuRegion.Slots, Source = MenuRegion.Slots, Focus = slot, Selection = slot }),
                Menu(still with { Source = MenuRegion.Slots, Selection = slot }), Menu(still with { Hover = new(MenuSpot.Slot, slot) }));
        Differ("a slot with and without a thing", Menu(still), Menu(still with { Page = page with { Slots = [new("worn", "Coat"), page.Slots[1]] } }));
        Differ("a tab", Menu(still), Menu(still with { Page = page with { ActiveTab = "second" } }), Menu(still with { Region = MenuRegion.Tabs, Focus = 0 }), Menu(still with { Region = MenuRegion.Tabs, Focus = 1 }),
            Menu(still with { Hover = new(MenuSpot.Tab, 0) }), Menu(still with { Page = page with { Tabs = [new("first", "FIRST"), new("second", "SECOND") { Unavailable = "No." }] } }));
        Differ("an action", Menu(still), Menu(still with { Focus = 0 }), Menu(still with { Hover = new(MenuSpot.Action, 0) }), Menu(still with { Page = page with { Actions = [new("use", "Use") { Unavailable = "No." }, page.Actions[1]] } }));
        Differ("the way back", Menu(still), Menu(still with { Hover = new(MenuSpot.Back) }));
        Differ("a heading", Menu(still), Menu(still with { Page = page with { Heading = new("PACK", "3 of 20") { IsWarning = true } } }));
        Differ("a switch", Menu(still with { Page = Row(new MenuSwitch("row", "Rain", true)) }), Menu(still with { Page = Row(new MenuSwitch("row", "Rain", false)) }));
        Differ("a bar", Gauge(0.66f, 0.66f), Gauge(0.66f, 0.9f), Gauge(0.9f, 0.66f), Gauge(0.9f, 0.9f), Gauge(1.1f, 1.1f), Gauge(0.9f, 1.1f), Gauge(1.1f, 0.9f));

        MenuControl text = new MenuTextField("row", "Name", "Lake", 24), key = new MenuKeyField("row", "Dig", "E");
        foreach (var (control, mode) in new[] { (text, MenuMode.Edit), (key, MenuMode.Listen) })
        {
            var focused = still with { Page = Row(control), Region = MenuRegion.Items, Focus = 0, Selection = 0 };
            Differ(control.Label, Menu(focused), Menu(focused with { Mode = mode, Asking = control, Draft = "Lake", Caret = 4 }), Menu(focused with { Page = Row(control with { Error = "No." }) }));
        }
        var drop = new MenuButton("drop", "Drop") { Question = new("Drop it?", "Drop", "Keep") };
        var asked = still with { Page = page with { Actions = [page.Actions[0], drop] }, Mode = MenuMode.Ask, Asking = drop };
        Differ("a question", Menu(asked), Menu(asked with { OnConfirm = true }), Menu(asked with { Hover = new(MenuSpot.Cancel) }), Menu(asked with { Hover = new(MenuSpot.Confirm) }));

        Func<InterfacePage, IInterfaceView> Gauge(float value, float planned) => Menu(still with { Page = page with { Gauges = [new("WEIGHT", "20 / 30 kg", value, planned)] } });
    }

    internal static void TheDisplayNeedsNoColor()
    {
        HudLevel[] levels = [HudLevel.Notable, HudLevel.Warning, HudLevel.Danger];
        var calm = new HudState("Summit Sea", new(new(100, HudLevel.Normal), new(0, HudLevel.Normal), new(60, HudLevel.Normal)), Load: new(20_000, 30_000, 9_000, 40_000, HudLevel.Normal));
        // The numbers stay the same, so they give no sign either.
        Differ("health", [.. levels.Select(level => Hud(calm with { Vitals = calm.Vitals with { Health = new(40, level) } }))]);
        Differ("air", [.. levels.Select(level => Hud(calm with { Vitals = calm.Vitals with { Air = new(20, level) } }))]);
        Differ("warmth", [.. levels.SelectMany(level => new[] { -60, 60 }.Select(warmth => Hud(calm with { Vitals = calm.Vitals with { Warmth = new(warmth, level) } })))]);
        Differ("a trend", [.. Enum.GetValues<HudTrend>().Select(trend => Hud(calm with { Vitals = calm.Vitals with { Health = new(40, HudLevel.Notable, trend) } }))]);
        Differ("the load", [.. new[] { HudLevel.Normal, HudLevel.Warning, HudLevel.Danger }.Select(level => Hud(calm with { Load = calm.Load with { Level = level } }, HudMode.Always))]);
        Differ("a notice", [.. Enum.GetValues<HudSeverity>().Select(severity => Hud(calm with { Notices = [Notice(severity)] }))]);
        Differ("a value of a device", [.. Enum.GetValues<HudLevel>().Where(static level => level != HudLevel.Notable).Select(level => Hud(calm with
        {
            Target = new(HudTargetKind.Device, "Smelter", [], null, new([new("MADE", "2 kW", 0.5f), new("USED", "2 kW", 0.5f, level)])),
        }))]);

        var build = new HudBuild("battery", 0, [new("metal", 4, 4)], true, true, "Here.", null, [new(Icon.Load, "1", "cube", 3), new(Icon.Load, "2", "long", 3)], []);
        Differ("the building strip", [.. new[] { build, build with { Ready = false }, build with { Chosen = 1 }, build with { Snap = false }, build with { Cost = [new("metal", 4, 1)] } }.Select(value => Hud(calm with { Build = value }))]);

        foreach (var example in CompassTests.Examples().Select(static example => example.State).Where(static state => state.Waypoint is { Meters: not null }).Take(1))
            Differ("a place", Compass(example), Compass(example with { Waypoint = example.Waypoint!.Value with { Meters = null } }), Compass(example with { Waypoint = null, Home = example.Waypoint }));
        var craft = InstrumentTests.Examples().Select(static example => example.State).First(static state => state.Craft is not null).Craft!.Value;
        Differ("the charge", [.. Enum.GetValues<CraftCharge>().Select(charge => Craft(craft with { Mode = CraftMode.Paused, Charge = charge }))]);
        Differ("a drive", [.. Enum.GetValues<CraftThrust>().Select(thrust => Craft(craft with { Thrust = thrust }))]);
        var flight = InstrumentTests.Examples().Select(static example => example.State).First(static state => state.Flight is not null).Flight!.Value;
        Differ("a flight", [.. Enum.GetValues<FlightLeg>().Select(leg => Craft(flight with { Leg = leg, Aborted = false })),
            Craft(flight with { Aborted = true })]);

        HudNotice Notice(HudSeverity severity)
        {
            var notices = new HudNotices();
            notices.Raise("The same words", HudTopic.Power, severity, 1);
            return notices.Read(1)[0];
        }
        static Func<InterfacePage, IInterfaceView> Hud(HudState state, HudMode mode = HudMode.Contextual)
        {
            var display = new HudDisplay();
            display.Update(state, mode, false, 1);
            // Everything has appeared, and no pulse is left.
            for (var now = 101; now < 3_000; now += 100)
                display.Update(state, mode, false, now);
            var frame = display.Update(state, mode, false, 3_000);
            return page => ViewTests.Show(new HudView(ViewTests.Wide), frame, page);
        }
        static Func<InterfacePage, IInterfaceView> Compass(CompassState state) => page => ViewTests.Show(new CompassView(ViewTests.Wide), state, page);
        static Func<InterfacePage, IInterfaceView> Craft(InstrumentState state) => page => ViewTests.Show(new InstrumentView(ViewTests.Wide), state, page);
    }

    private static Func<InterfacePage, IInterfaceView> Menu(MenuState state) => page => ViewTests.Show(new MenuView(ViewTests.Wide), state, page);

    private static void Differ(string what, params ReadOnlySpan<Func<InterfacePage, IInterfaceView>> states)
    {
        foreach (var room in Rooms)
        {
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = 0; index < states.Length; index++)
            {
                // Only what has a color loses it. Shape, place, icon, text and line width stay.
                var shapes = string.Join('\n', states[index](room).Marks.ToArray().Select(static mark => mark with { Tone = default }));
                Check(seen.TryAdd(shapes, index), $"Only the color tells the states {seen.GetValueOrDefault(shapes)} and {index} of {what} apart in {room.Width} x {room.Height}");
            }
        }
    }
}
