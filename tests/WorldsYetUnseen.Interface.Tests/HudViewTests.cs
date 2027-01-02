using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>When the parts of the HUD appear, and that they never cover each other.</summary>
internal static class HudViewTests
{
    private static readonly HudVitals Healthy = new(new(100, HudLevel.Normal), new(0, HudLevel.Normal), new(60, HudLevel.Normal), Celsius: 12);
    private static readonly HudState Calm = new("Far Horizon", Healthy, Tool: new(HudToolKind.Dig, 3, "basalt"),
        Load: new(8_400, 30_000, 9_000, 40_000, HudLevel.Normal), Carried: new(4, 2, 9));
    private static readonly HudTarget Workbench = new(HudTargetKind.Device, "Workbench", [new(HudActionKind.Use, "U", "recipes"), new(HudActionKind.Take, "Shift+U", "take finished")],
        "Working on a dig module\nReady in 42 s\nPower 1.2 of 1.5 kW\nMetal 3 of 4");

    /// <summary>The pictures of the design and the worst cases. Each is a frame long after everything has appeared.</summary>
    internal static IEnumerable<(string Name, HudFrame Frame)> Frames()
    {
        yield return ("healthy", Still(Calm));
        yield return ("always", Still(Calm with { Target = new(HudTargetKind.Ground, "Slate", [new(HudActionKind.Mine, "E", "mine")]) }, HudMode.Always));
        yield return ("target", Still(Calm with { Target = Workbench }));
        yield return ("cold", Still(Calm with { Vitals = Cold }));
        yield return ("heat", Still(Calm with { Vitals = Healthy with { Warmth = new(64, HudLevel.Warning, HudTrend.Rising), Celsius = 47 } }));
        yield return ("diving", Still(Calm with { Vitals = Healthy with { Air = new(12, HudLevel.Warning, HudTrend.Falling), Celsius = 7, InWater = true }, Guide = Swim }));
        yield return ("overloaded", Still(Calm with { Load = new(34_200, 30_000, 31_000, 40_000, HudLevel.Warning) }));
        yield return ("held", Still(Calm with { Load = new(64_200, 30_000, 31_000, 40_000, HudLevel.Danger), Hold = new(HudHoldKind.Overload, "Movement held by carried load", "I inventory") }));
        yield return ("building", Still(Building));
        yield return ("building in trouble", Still(Building with
        {
            Vitals = Cold with { Air = new(0, HudLevel.Danger), Harm = HudHarm.Cold | HudHarm.NoAir }, Load = new(64_200, 30_000, 131_000, 140_000, HudLevel.Danger),
            Hold = new(HudHoldKind.Overload, "Movement held by carried load", "I inventory"),
        }, notices: [.. Long, ("Aim at a generator, battery, smelter, workbench, heater or junction within 4 m.\nMove closer.", HudTopic.Build, HudSeverity.Warning)]));
        yield return ("question", Still(Building with { Build = Strip with { Question = new("Dismantle would overload you", "34.2/30 kg · 31/40 L\nLoad 114 % · weight limits", [new(HudActionKind.Confirm, "Enter", "confirm"), new(HudActionKind.Cancel, "Esc", "cancel")]) } }));
        yield return ("bars", Still(Calm with { Target = Bars }));
        yield return ("bars held", Still(Calm with { Vitals = Cold, Target = Bars }, notices: Long));
        yield return ("refused", Still(Calm with { Target = Workbench }, notices: [("This world is read-only.", HudTopic.Device, HudSeverity.Warning)]));
        yield return ("loading", Still(Calm with { Hold = new(HudHoldKind.Loading, "Loading planet terrain", "\nFar Horizon\nSeed 42\nGenerator 7\n\nWaiting for safe collision and presentation") }));
        yield return ("longest", Still(Calm with
        {
            Vitals = Cold with { Air = new(0, HudLevel.Danger), Harm = HudHarm.Cold | HudHarm.NoAir }, Guide = Swim, Target = Workbench,
            Tool = new(HudToolKind.Build, 0, "Reinforced window with a long name"), Load = new(64_200, 30_000, 131_000, 140_000, HudLevel.Danger),
            Hold = new(HudHoldKind.Overload, "Movement held by carried load", "I inventory"),
        }, notices: Long));
        yield return ("longest refusal", Still(Calm with { Vitals = Cold, Guide = Swim, Target = Workbench },
            notices: [.. Long, ("Mining blocked. Terrain retained.\nThe pack cannot hold 27 stone and 3 ember ore. Remove something first.\nA small hole may still work. H switches.", HudTopic.Terrain, HudSeverity.Warning)]));
    }

    private static readonly HudBuild Strip = new("coal generator", 2, [new("ore", 12, 4), new("stone", 20, 0)], false, false, "Carry the ore required by the block.", null,
        [.. Enumerable.Range(1, 9).Select(static key => new HudBlock((Icon)((int)Icon.Block + key - 1), $"Num {key}", "workbench", 120 * (key % 2)))],
        [new(HudActionKind.Place, "Left mouse", "place"), new(HudActionKind.Dismantle, "X", "dismantle"), new(HudActionKind.Cable, "C", "cable"),
            new(HudActionKind.Turn, "R/Shift+R", "turn"), new(HudActionKind.Snap, "G", "snap"), new(HudActionKind.NewGrid, "N", "new grid"), new(HudActionKind.Close, "B/Esc", "close")]);
    private static readonly HudState Building = Calm with { Tool = new(HudToolKind.Build, 0, "coal generator"), Build = Strip };
    private static readonly HudTarget Bars = Workbench with
    {
        Reading = new([new("FINISHED", "1 / 3", 1 / 3f), new("NEXT", "40 %", .4f), new("MADE", "3.0 kW", .5f), new("USED", "3.0 kW", .5f, HudLevel.Warning), new("STORED", "120.5/120.0 kWh", 1)],
            "Dig module: 1 finished · 2 to do · next 40 %\nUses 1.0 of 1.0 kW", "POWER SHORTAGE: 1.0 kW missing")
    };
    private static readonly HudVitals Cold = Healthy with
    {
        Health = new(61, HudLevel.Danger, HudTrend.Falling), Warmth = new(-100, HudLevel.Danger, HudTrend.Falling), Harm = HudHarm.Cold, Celsius = -38
    };
    private static readonly HudGuide Swim = new(HudGuideKind.Swimming, [new(HudActionKind.Dive, "Left Shift", "dive"), new(HudActionKind.Rise, "Space", "rise")]);
    private static readonly (string, HudTopic, HudSeverity)[] Long =
    [
        ("Autosave failed. Your earlier saves were kept.\nCheck storage access and free space, or press F5 to save.", HudTopic.Autosave, HudSeverity.Error),
        ("The fall cost 35 health.\nYou are badly hurt. Rest somewhere warm until you have recovered.", HudTopic.Life, HudSeverity.Error),
        ("Power shortage. Refuel a generator or build another one.", HudTopic.Power, HudSeverity.Warning),
    ];

    private static HudFrame Still(HudState state, HudMode mode = HudMode.Contextual, (string, HudTopic, HudSeverity)[]? notices = null)
    {
        var display = new HudDisplay();
        display.Update(state, mode, false, 1);
        var raised = new HudNotices();
        foreach (var (text, topic, severity) in notices ?? [])
            raised.Raise(text, topic, severity, 1);
        state = state with { Notices = raised.Read(1), Latest = raised.Latest(1) };
        for (var now = 2; now < 1_000; now += 100)
            display.Update(state, mode, false, now);
        return display.Update(state, mode, false, 1_000);
    }

    internal static void NothingCoversAnything()
    {
        foreach (var (name, frame) in Frames())
        foreach (var (width, height) in new[] { (960, 540), (1280, 720), (1920, 1080), (5120, 2160) })
        foreach (var player in new[] { 1f, 2f })
        {
            var page = InterfacePage.Fit(width, height, 1, player);
            var view = ViewTests.Show(new HudView(ViewTests.Wide), frame, page);
            var place = $"{name} at {width} x {height}, {player}";
            var panels = new List<Box>();
            foreach (ref readonly var mark in view.Marks)
                if (mark is { Kind: MarkKind.Rectangle, Border: 0, Box.Width: > 20 } && mark.Tone == page.Palette.Panel)
                    panels.Add(mark.Box);
            var exclusive = frame.State.Hold?.IsExclusive == true;
            var reticle = Box.At(page.Width / 2 - 12, page.Height / 2 - 12, 24, 24);
            for (var index = 0; index < panels.Count; index++)
            {
                Check(page.Content.Inset(-.01f).Contains(panels[index]), $"{place}: {panels[index]} reaches into the margin");
                Check(exclusive || !Meet(panels[index], reticle), $"{place}: {panels[index]} covers the reticle");
                for (var other = 0; other < index; other++)
                    Check(!Meet(panels[index], panels[other]), $"{place}: {panels[index]} covers {panels[other]}");
            }
            foreach (ref readonly var mark in view.Marks)
            {
                var box = mark.Box;
                Check(mark.Kind == MarkKind.Rectangle || panels.Exists(panel => panel.Inset(-.01f).Contains(box)), $"{place}: no panel behind {mark}");
            }
        }

        static bool Meet(Box one, Box two) => one.Intersect(two) is { Width: > .01f, Height: > .01f };
    }

    internal static void AHealthyPlayerSeesOnlyTheReticle()
    {
        foreach (var mode in new[] { HudMode.Contextual, HudMode.Essential })
            Check(ViewTests.Show(new HudView(ViewTests.Wide), Still(Calm with { Target = new(HudTargetKind.Ground, "Slate", []) }, mode), InterfacePage.Fit(1920, 1080)).Marks.Length == 2,
                $"{mode} shows more than the reticle.");
        var always = Still(Calm, HudMode.Always);
        Check(always is { Health.IsVisible: true, Warmth.IsVisible: true, Air.IsVisible: true, Tool: 1 }, "Always on hides something.");
    }

    internal static void LostHealthIsAlwaysExplained()
    {
        foreach (var mode in Enum.GetValues<HudMode>())
        foreach (var (harm, word) in new[] { (HudHarm.Cold, "ypothermia"), (HudHarm.Heat, "eat stroke"), (HudHarm.NoAir, "No air"), (HudHarm.Cold | HudHarm.NoAir, "ypothermia"), (HudHarm.Heat | HudHarm.NoAir, "No air") })
        {
            var frame = Still(Calm with { Vitals = Healthy with { Health = new(80, HudLevel.Danger, HudTrend.Falling), Harm = harm } }, mode);
            Check(frame.Health is { Opacity: 1 } && frame.Health.Value.Note!.Contains(word, StringComparison.Ordinal), $"{mode} does not name {harm}.");
        }
        foreach (var mode in Enum.GetValues<HudMode>())
            Check(Still(Calm, mode, [("The fall cost 35 health.", HudTopic.Life, HudSeverity.Error)]).Notices.First == 1, $"{mode} hides the fall.");
    }

    internal static void ChangesStayFourSeconds()
    {
        var display = new HudDisplay();
        Check(Show(Calm, 1).Tool == 0, "The first state looks like a change.");
        var mined = Calm with { Carried = new(5, 2, 12) };
        Show(mined, 1_000);
        Check(Show(mined, 1_200) is { Tool: 1, Gain: { Opacity: 1, Value: { Ore: 1, Coal: 0, Stone: 3 } } }, "The gain is wrong.");
        var more = mined with { Carried = new(5, 3, 15) };
        Show(more, 3_000);
        Check(Show(more, 3_200).Gain.Value == new HudGain(1, 1, 6), "Gains are not collected.");
        Check(Show(more, 3_000 + HudDisplay.ChangeMilliseconds - 1) is { Tool: 1, Gain.Opacity: 1 }, "The gain leaves early.");
        Check(Show(more, 3_000 + HudDisplay.ChangeMilliseconds + 99) is { Tool: > 0 and < 1 }, "The tool does not fade.");
        Check(Show(more, 9_000) is { Tool: 0, Gain.Opacity: 0 }, "The gain stays.");
        // Stone that is spent is no gain, and another world brings its own pack.
        Show(more with { Carried = new(5, 3, 2) }, 10_000);
        Check(Show(more with { Carried = new(5, 3, 2) }, 10_200) is { Tool: 1, Gain.Opacity: 0 }, "Spent stone looks like a gain.");
        Check(Show(Calm with { World = "Ember Ridges", Load = default, Carried = default }, 20_000).Tool == 0 && Show(Calm with { World = "Ember Ridges" }, 20_100) is { Tool: 0, Gain.Opacity: 0 },
            "A loaded pack looks like a gain.");

        HudFrame Show(HudState state, long now) => display.Update(state, HudMode.Contextual, false, now);
    }

    internal static void PartsFadeAndReducedMotionSwitches()
    {
        var aimed = Calm with { Target = Workbench };
        foreach (var reduced in new[] { false, true })
        {
            var display = new HudDisplay();
            HudFrame Show(HudState state, long now) => display.Update(state, HudMode.Contextual, reduced, now);
            Show(Calm, 1_000);
            Check(Show(aimed, 1_060).Target.Opacity is var half && (reduced ? half == 1 : half is > .4f and < .6f), "The target appears wrong.");
            Check(Show(aimed, 1_200).Target.Opacity == 1, "The target does not appear.");
            var leaving = Show(Calm, 1_300).Target;
            Check(reduced ? leaving == default : leaving is { Opacity: > .4f and < .6f } && leaving.Value == Workbench, "The target leaves wrong.");
            Check(Show(Calm, 1_500).Target == default, "The target stays.");
            var hurt = Calm with { Vitals = Cold };
            Check(Show(hurt, 2_000).Warmth.Value.Pulse == (reduced ? 0 : 1) && Show(hurt, 2_000 + HudDisplay.PulseMilliseconds).Warmth.Value.Pulse == 0 &&
                Show(hurt, 9_000).Warmth.Value.Pulse == 0, "A danger pulses wrong.");
            var wall = Calm with { Hold = new(HudHoldKind.Terrain, "Movement held", "Contact") };
            Check(!Show(wall, 9_010).Hold.IsVisible && Show(wall, 9_000 + HudDisplay.HoldDelayMilliseconds).Hold.IsVisible, "A short hold flickers.");
            var notices = new HudNotices();
            notices.Raise("Saved.", HudTopic.Save, HudSeverity.Hint, 10_000);
            var saved = Calm with { Notices = notices.Read(10_000), Latest = notices.Latest(10_000) };
            Show(Calm, 10_000);
            Check(Show(saved, 10_060).Notices.First is var rising && (reduced ? rising == 1 : rising is > .4f and < .6f) &&
                Show(saved, 10_000 + HudNotices.LifetimeMilliseconds).Notices.First == 0, "A notice fades wrong.");
        }
    }

    internal static void RefusalsTakeThePlaceOfTheTarget()
    {
        var frame = Still(Calm with { Target = Workbench }, HudMode.Essential, [("Saved.", HudTopic.Save, HudSeverity.Hint), ("Aim closer. Move up.", HudTopic.Terrain, HudSeverity.Warning)]);
        Check(frame.Refusal is { Opacity: 1, Value: { Step: "Move up." } } && frame.Notices == default && !frame.Target.IsVisible, "The refusal is hidden or shown twice.");
    }

    internal static void ErrorsAreNeverCrowdedOut()
    {
        var wall = new HudHold(HudHoldKind.Terrain, "Movement held", "Contact");
        foreach (var (name, state) in new[] { ("device", Calm with { Target = Workbench }), ("wall", Calm with { Target = Workbench, Hold = wall }),
            ("building", Building), ("load", Calm with { Hold = new(HudHoldKind.Overload, "Movement held by carried load", "I inventory") }) })
        foreach (var refused in new[] { false, true })
        foreach (var (width, height) in new[] { (960, 540), (1280, 720), (1920, 1080) })
        {
            var frame = Still(state, notices: refused ? [.. Long[..2], ("This world is read-only.", HudTopic.Device, HudSeverity.Warning)] : Long[..2]);
            var words = new List<string>();
            foreach (ref readonly var mark in ViewTests.Show(new HudView(ViewTests.Wide), frame, InterfacePage.Fit(width, height)).Marks)
                words.Add(mark.Text);
            foreach (var word in (string[])(refused ? ["The fall cost 35", "Autosave failed", "read-only"] : ["The fall cost 35", "Autosave failed"]))
                Check(words.Exists(text => text.Contains(word, StringComparison.Ordinal)), $"{name}, {refused}, {width}: {word} is missing in {string.Join(" / ", words)}");
        }
    }

    internal static void AdviceAboutAPlaceIsWholeOrWaits()
    {
        var mouth = new HudGuide(HudGuideKind.CaveMouth, [], "Cave mouth 3.1 m\nFollow the ramp ahead | W to walk");
        foreach (var (width, height) in new[] { (960, 540), (1280, 720), (1920, 1080) })
        for (var count = 0; count <= Long.Length; count++)
        foreach (var target in new[] { null, Workbench })
        {
            var view = ViewTests.Show(new HudView(ViewTests.Wide), Still(Calm with { Guide = mouth, Target = target }, HudMode.Always, Long[^count..]), InterfacePage.Fit(width, height));
            var shown = view.Marks.ToArray().Where(static mark => mark.Text.StartsWith("Cave mouth", StringComparison.Ordinal)).ToArray();
            var place = $"{width} x {height} with {count} notices{(target is null ? "" : " and a target")}";
            Check(shown.Length == 1 || shown.Length == 0 && (count > 0 || target is not null), $"The advice is missing in {place}.");
            Check(shown.All(static mark => mark.Style.MaximumLines == 0), $"The advice is cut in {place}.");
        }

        // A new world starts beside the mouth, together with a long notice about the keys.
        var display = new HudDisplay();
        var notices = new HudNotices();
        notices.Raise("W A S D to explore | E mine | F fill\nEsc session menu | F5 save | F10 save and leave\nI inventory · B build", HudTopic.General, HudSeverity.Hint, 1);
        long first = 0, last = 0;
        for (var now = 1L; now < 15_000; now += 100)
            if (display.Update(Calm with { Guide = mouth, Notices = notices.Read(now), Latest = notices.Latest(now) }, HudMode.Contextual, false, now).Guide.Opacity == 1)
                (first, last) = (first == 0 ? now : first, now);
        Check(first is > HudNotices.LifetimeMilliseconds and < HudNotices.LifetimeMilliseconds + 500 && last - first is > 3_500 and < 4_500, $"The advice shows from {first} to {last} ms.");
    }

    internal static void ARefusalStaysAtItsTarget()
    {
        var display = new HudDisplay();
        var notices = new HudNotices();
        HudFrame Show(HudTarget? target, long now) => display.Update(Calm with { Target = target, Notices = notices.Read(now), Latest = notices.Latest(now) }, HudMode.Contextual, false, now);
        Show(Workbench, 1_000);
        notices.Raise("The workbench is busy.", HudTopic.Device, HudSeverity.Warning, 1_200);
        Show(Workbench, 1_200);
        Check(Show(Workbench with { Details = "Ready in 41 s" }, 1_400) is { Refusal.Opacity: 1, Notices.First: 0 }, "The refusal left its target.");
        Check(Show(null, 1_500).Refusal.Opacity == 1, "The refusal left without another target.");
        var bed = new HudTarget(HudTargetKind.Bed, "Bed", []);
        Check(Show(bed, 1_600) is { Refusal.IsVisible: false, Notices.First: 1, Target: { IsVisible: true, Value.Name: "Bed" } }, "The refusal hides another target.");
        // Quick repeats must not start from nothing each time.
        for (var now = 2_000; now < 3_000; now += 50)
        {
            notices.Raise($"Refused {now}.", HudTopic.Device, HudSeverity.Warning, now);
            Check(Show(bed, now).Refusal.Opacity == 1, $"The refusal at {now} flickers.");
        }
    }

    internal static void ATouchedWallChangesNothing()
    {
        var display = new HudDisplay();
        HudFrame Show(HudState state, long now) => display.Update(state, HudMode.Contextual, false, now);
        var cave = Calm with { Guide = new(HudGuideKind.CaveExit, [], "Walk up the ramp to leave"), Target = new(HudTargetKind.Deposit, "Coal", []) };
        var wall = Calm with { Hold = new(HudHoldKind.Terrain, "Movement held", "Contact") };
        Check(!Show(wall, 1_000).Hold.IsVisible, "The first frame shows a short hold.");
        Show(cave, 1_100);
        Show(cave, 1_300);
        Check(Show(wall, 1_320) is { Guide.Opacity: 1, Target.Opacity: 1, Hold.IsVisible: false }, "A touched wall hides something.");
        Show(cave, 1_340);
        Show(wall, 5_000);
        Check(Show(cave, 5_400) is { Guide.IsVisible: false, Target.Opacity: 1 }, "A touched wall repeats the advice.");
        // Another hold before it does not count.
        Show(Calm with { Hold = new(HudHoldKind.Climb, "Climbing exit rope") }, 6_000);
        Show(Calm with { Hold = new(HudHoldKind.Climb, "Climbing exit rope") }, 7_000);
        Check(Show(wall, 7_010).Hold is var hold && hold.Value != wall.Hold, "A hold after another one comes at once.");
        // A clock that goes back must not make anything brighter than visible.
        Show(cave, 8_000);
        Check(Show(Calm, 7_000).Target.Opacity <= 1, "The opacity is above 1.");
    }

    internal static void ASessionStartsQuiet()
    {
        var display = new HudDisplay();
        display.Update(Calm, HudMode.Contextual, false, 1_000);
        display.Reset();
        Check(display.Update(Calm with { Carried = new(50, 2, 9) }, HudMode.Contextual, false, 1_100) is { Tool: 0, Gain.IsVisible: false }, "Another world of the same name brings a gain.");
    }

    internal static void AStillHudAllocatesNothing()
    {
        var display = new HudDisplay();
        var view = new HudView(ViewTests.Wide);
        var page = InterfacePage.Fit(1920, 1080);
        var state = Calm with { Vitals = Cold, Target = Workbench };
        for (var now = 1; now < 9_000; now += 10)
            view.Update(display.Update(state, HudMode.Contextual, false, now), page);
        var revision = view.Revision;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var now = 9_000; now < 19_000; now += 10)
            view.Update(display.Update(state, HudMode.Contextual, false, now), page);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && view.Revision == revision, $"A still HUD allocated {allocated} bytes and was drawn {view.Revision - revision} times.");
    }

    internal static void TheMirrorKeepsTheSidebar()
    {
        foreach (var (name, frame) in Frames())
        {
            var mirror = ViewTests.Show(new HudView(ViewTests.Wide), frame, InterfacePage.Fit(1920, 1080)).Mirror;
            Check(mirror.StartsWith((HudText.Sidebar(frame.State) ?? "").TrimEnd(), StringComparison.Ordinal), $"{name}: the mirror says {mirror}");
            Check(name != "overloaded" || mirror == "Hole 3 x 3 · basalt\n34.2 / 30 kg\nOVERLOADED", $"{name}: the mirror says {mirror}");
        }
    }
}
