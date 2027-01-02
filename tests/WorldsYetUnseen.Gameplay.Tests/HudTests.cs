using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The state behind the display: what the rules of the game put into it, and the words that scripts and players know.</summary>
internal static class HudTests
{
    private static readonly HudVitals Healthy = Read(SurvivalState.Healthy);
    private static readonly HudState Calm = new("Ember Caves", Healthy);

    internal static void VitalsFollowTheRulesAtTheirLimits()
    {
        foreach (var (health, value, level) in new (ushort, int, HudLevel)[] { (10_000, 100, HudLevel.Normal), (9_999, 100, HudLevel.Notable),
            (9_900, 99, HudLevel.Notable), (1, 1, HudLevel.Notable), (0, 0, HudLevel.Danger) })
            Check(Read(new(health, 0, 0, 0)).Health == new HudVital(value, level), $"Health {health} shows {Read(new(health, 0, 0, 0)).Health}.");
        foreach (var sign in new[] { -1, 1 })
            foreach (var (warmth, value, level) in new (int, int, HudLevel)[] { (0, 0, HudLevel.Normal), (99, 0, HudLevel.Normal), (100, 1, HudLevel.Notable),
                (4_999, 49, HudLevel.Notable), (5_000, 50, HudLevel.Warning), (9_999, 99, HudLevel.Warning), (10_000, 100, HudLevel.Danger) })
            {
                var vitals = Read(new(9_000, (short)(sign * warmth), 0, 0));
                var harm = warmth < 10_000 ? HudHarm.None : sign < 0 ? HudHarm.Cold : HudHarm.Heat;
                Check(vitals.Warmth == new HudVital(sign * value, level) && vitals.Harm == harm &&
                    vitals.Health.Level == (harm == HudHarm.None ? HudLevel.Notable : HudLevel.Danger), $"Warmth {sign * warmth} shows {vitals}.");
            }
        foreach (var (used, seconds, level) in new (int, int, HudLevel)[] { (0, 60, HudLevel.Normal), (1, 60, HudLevel.Notable), (60, 59, HudLevel.Notable),
            (BreathState.Warning - 1, 16, HudLevel.Notable), (BreathState.Warning, 15, HudLevel.Warning),
            (BreathState.Capacity - 1, 1, HudLevel.Warning), (BreathState.Capacity, 0, HudLevel.Danger) })
            Check(Read(SurvivalState.Healthy, used, below: true) is var vitals && vitals.Air == new HudVital(seconds, level) &&
                vitals.Harm == (used == BreathState.Capacity ? HudHarm.NoAir : HudHarm.None), $"Air {used} shows {vitals}.");
        // Above the surface air comes back, so little air is no danger.
        Check(Read(SurvivalState.Healthy, BreathState.Warning, below: false).Air.Level == HudLevel.Notable &&
            Read(SurvivalState.Healthy, BreathState.Capacity, below: false).Harm == HudHarm.None, "Air above the surface warns.");
        Check(HudSurvival.Read(SurvivalState.Healthy, default, false, -.4, null) is { Celsius: 0, InWater: false } &&
            HudSurvival.Read(SurvivalState.Healthy, default, false, 9, 3.6) is { Celsius: 4, InWater: true }, "The temperature is wrong.");
    }

    internal static void TheSidebarKeepsItsWords()
    {
        Text(null, Calm);
        var hurt = Read(new(5_401, -10_000, 0, 0), air: -3);
        Text("Health 55\nHYPOTHERMIA 100 · air -3 °C", Calm with { Vitals = hurt });
        Text("Heat 50 · water 41 °C", Calm with { Vitals = HudSurvival.Read(new(10_000, 5_000, 0, 0), default, false, 20, 41) });

        HudList<HudAction> mine = [new(HudActionKind.Mine, "E", "mine"), new(HudActionKind.HoleSize, "H", "small hole"),
            new(HudActionKind.Fill, "Q", "fill"), new(HudActionKind.Scan, "F", "scan")];
        var exit = new HudGuide(HudGuideKind.CaveExit, [new(HudActionKind.Menu, "Esc", "session menu"), new(HudActionKind.Save, "F5", "save"),
            new(HudActionKind.SaveAndLeave, "F10", "save and leave")], "Walk up the ramp to leave");
        var below = Calm with { Target = new(HudTargetKind.Ground, "Slate", mine), Guide = exit, Carried = new(3, 2, 7) };
        const string keys = "E mine · H small hole | Q fill | F scan\nEsc session menu | F5 save | F10 save and leave\nWalk up the ramp to leave";
        Text($"Ember Caves | Ore 3 | Coal 2 | Stone 7\nTarget: Slate\n{keys}", below);
        Text($"Ember Caves | Ore 3 | Stone 7\nAim at terrain 3.5–10 m away\n{keys}", below with
        {
            Target = new(HudTargetKind.OutOfReach, "Aim at terrain 3.5–10 m away", mine), Carried = new(3, null, 7)
        });
        Text("Ember Caves | Ore 3 | Coal 2 | Stone 7\nCave mouth 12.0 m", below with { Target = null, Guide = new(HudGuideKind.CaveMouth, [], "Cave mouth 12.0 m") });
        var deposit = Calm with { Target = new(HudTargetKind.Deposit, "Coal", [new(HudActionKind.Mine, "E", "mine"), new(HudActionKind.HoleSize, "H", "large hole")]), Carried = new(0, 1, 2) };
        Text("Target: Coal\nOre 0 | Coal 1 | Stone 2\nE mine · H large hole", deposit);

        var swim = new HudGuide(HudGuideKind.Swimming, [new(HudActionKind.Dive, "Shift", "dive"), new(HudActionKind.Rise, "Space", "rise")]);
        Text("Shift dive · Space rise", Calm with { Guide = swim });
        Text("Air 59 s", Calm with { Guide = swim, Vitals = Read(SurvivalState.Healthy, 60, true) });
        Text("Air for 15 s. Swim up: Space", Calm with { Guide = swim, Vitals = Read(SurvivalState.Healthy, BreathState.Warning, true) });
        Text("No air left. This costs health until you reach the surface.", Calm with { Guide = swim, Vitals = Read(SurvivalState.Healthy, BreathState.Capacity, true) });

        // A notice replaces the ground and the hold, follows a device, and belongs to an open panel.
        var notices = new HudNotices();
        notices.Raise("Saved generation 4", HudTopic.Save, HudSeverity.Hint, 0);
        var latest = notices.Latest(0);
        var heater = new HudTarget(HudTargetKind.Device, "Heater", [new(HudActionKind.Use, "U", "switch on")], "Off\nHeat 0 %");
        Text("Saved generation 4", below with { Latest = latest });
        Text("Saved generation 4", Calm with { Latest = latest, Hold = new(HudHoldKind.Terrain, "Movement held", "Contact") });
        Text("Heater\nOff\nHeat 0 %\n\nU switch on\n\nSaved generation 4", Calm with { Target = heater, Latest = latest });
        Text("Build · cube · 1 stone · Snap on\nPlacement valid.\n\n1 cube\nE place\n\nSaved generation 4", Calm with
        {
            Target = heater, Latest = latest, Build = new("cube", 0, [new("stone", 1, 4)], true, true, "Placement valid.", null, [new(Icon.Block, "1", "cube", 4)], [new(HudActionKind.Place, "E", "place")])
        });
        Text("Movement held by carried load\nI inventory", below with { Hold = new(HudHoldKind.Overload, "Movement held by carried load", "I inventory") });
        Text("Climbing exit rope", below with { Hold = new(HudHoldKind.Climb, "Climbing exit rope") });
        Text("Loading planet terrain\n\nFar Horizon", below with { Latest = latest, Vitals = hurt, Hold = new(HudHoldKind.Loading, "Loading planet terrain", "\nFar Horizon") });

        Text("Health 55\nHYPOTHERMIA 100 · air -3 °C\n\nYour bundle 12 m\nBearing +34° right\n\nHome beacon out of range\n\nCamp 0 m\nYou are here.\n\nMark base\n3.5 m · Directly above.",
            Calm with
            {
                Vitals = hurt,
                Places = [new(HudPlaceKind.Bundle, "Your bundle", 12.4, 0, 34, "Bearing +34° right"), new(HudPlaceKind.Home, "Home beacon"),
                    new(HudPlaceKind.Waypoint, "Camp", 0), new(HudPlaceKind.Mark, "base", 3.5, 3.5, null, "Directly above.")]
            });
    }

    internal static void PlacesAgreeWithTheBearing()
    {
        var foot = new PlanetVector(4000, 0, 0);
        PlanetVector Look() => new(0, 1, 0);
        foreach (var degrees in new[] { -170, -90, -45, 0, 30, 90, 179 })
        {
            var angle = degrees * Math.PI / 180;
            // To the right of a view along Y with X up lies -Z or +Z; the text decides which.
            var target = new PlanetVector(4000, 200 * Math.Cos(angle), 200 * Math.Sin(angle));
            var bearing = PlanetBearing.Measure(foot, target, Look)!.Value;
            var place = bearing.ToPlace(HudPlaceKind.Waypoint, "Camp", target);
            Check(Math.Abs(Math.Abs(place.Degrees!.Value) - Math.Abs(degrees)) < 1e-6 && place.Position == new HudPoint(target.X, target.Y, target.Z) &&
                place.Direction!.StartsWith(FormattableString.Invariant($"Bearing {place.Degrees:+0;-0;0}° "), StringComparison.Ordinal), $"The angle does not match: {place}");
        }
        Check(PlanetBearing.Measure(foot, new(3900, 0, 0), Look) is { Degrees: null, Altitude: -100 }, "A place straight below has an angle.");
        Check(HomeBeacon.Find(new(4000, 2000, 0), foot, Look) is { Meters: null, Position: null, Degrees: null, Direction: null }, "A home out of range can be located.");
    }

    internal static void AnUnchangedStateAllocatesNothing()
    {
        var notices = new HudNotices();
        notices.Raise("Mining held. Wait.", HudTopic.Terrain, HudSeverity.Warning, 0);
        HudList<HudAction> actions = [new(HudActionKind.Mine, "E", "mine")];
        var places = Places();
        var health = new HudTrendMeter();
        var shown = Build(places);
        Check(Places() == places && Places().GetHashCode() == places.GetHashCode() && Places() != default(HudList<HudPlace>) && default(HudList<HudPlace>).Equals([]),
            "Lists are not compared by their content.");
        Check(shown == Build(Places()) && shown != Build(default) && shown != shown with { Carried = new(1, null, 0) }, "States are not compared by their content.");
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 1_000; frame++)
        {
            health.Observe(9_000, frame);
            notices.Raise("Mining held. Wait.", HudTopic.Terrain, HudSeverity.Warning, 1);
            if (Build(places) != shown)
                throw new InvalidOperationException("An unchanged state differs.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"An unchanged state allocates {allocated} bytes.");

        HudState Build(HudList<HudPlace> around) => new("Ember Caves", Read(new(9_000, -200, 0, 0), air: -3), Carried: new(1, 2, 3),
            Tool: new(HudToolKind.Dig, 3, "basalt"), Load: new(1, 2, 3, 4, HudLevel.Normal), Notices: notices.Read(1), Latest: notices.Latest(1),
            Places: around, Guide: null, Target: Target(actions));
        static HudList<HudPlace> Places() => [new(HudPlaceKind.Home, "Home beacon", 80, 1, 4, "Bearing +4° ahead", new(1, 2, 3))];
    }

    private static HudTarget? _target;
    private static HudTarget Target(HudList<HudAction> actions) => _target ??= new(HudTargetKind.Deposit, "Coal", actions);

    private static HudVitals Read(SurvivalState state, int used = 0, bool below = false, double? air = null) =>
        HudSurvival.Read(state, new((ushort)used), below, air, null);

    private static void Text(string? expected, in HudState state)
    {
        var text = HudText.Sidebar(state);
        Check(text == expected, $"The sidebar shows [{text}] instead of [{expected}].");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
