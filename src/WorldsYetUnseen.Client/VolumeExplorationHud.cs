using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Collects what the display shows. Every value is read from its owner; nothing here changes the game.</summary>
internal sealed partial class VolumeExploration
{
    private HudState _hud;
    private bool _hudWritten;
    private string? _hudText;
    private readonly HudDisplay _hudDisplay = new();
    private HudTrendMeter _healthTrend, _warmthTrend, _airTrend;
    private HudMemo<(HudHoldKind, VolumeQueryStatus, KeyBindings), HudHold> _holdMemo;
    private HudMemo<(CaveInventory, bool), HudCarried> _carriedMemo;
    private HudMemo<KeyBindings, HudGuide> _swimmingMemo, _risingMemo;
    private HudMemo<(string, HudTargetKind, KeyBindings, bool, bool), HudTarget> _groundMemo;

    /// <param name="status">Why the planned step was held, or null when it was not.</param>
    private HudState ReadHud(VolumeStreamingCoordinator terrain, PlanetWalkState state, VolumeQueryStatus? status)
    {
        var now = Environment.TickCount64;
        var inventory = ReadInventory();
        var load = inventory?.Items.Load;
        var loadHeld = load?.MovementHeld == true;
        var build = _constructionOpen ? ReadBuild(inventory) : null;
        var hold = ReadHold(status, loadHeld);
        var target = _constructionOpen || loadHeld ? null : FindUsableTarget(terrain, state);
        HudGuide? guide = null;
        if (build is null && hold is null)
        {
            guide = cave is null ? GuideSwimmer(state.Position) : GuideInCave(terrain, state);
            if (target is null && (cave is null || guide!.Kind == HudGuideKind.CaveExit))
                target = FindGroundTarget(terrain, state);
        }
        return new(PlanetName, ReadVitals(inventory, state.Position, now), hold, target, guide,
            _constructionOpen ? new(HudToolKind.Build, 0, BuildStrip.Name(_buildType))
                : new(HudToolKind.Dig, 2 * DigHalfWidth + 1, cave is not null ? null : _material == ReferenceTerrainMaterial.Basalt ? "basalt" : "ochre stone"),
            load is { } carried ? new(carried.Weight, carried.WeightCapacity, carried.Volume, carried.VolumeCapacity,
                carried.MovementHeld ? HudLevel.Danger : carried.Overloaded ? HudLevel.Warning : HudLevel.Normal) : default,
            ReadCarried(inventory), _notices.Read(now), _notices.Latest(now), ReadWayfinding(state), build);
    }

    /// <summary>Publishes a state to the sidebar and to the interface in the game. Text is written only when the state has changed.</summary>
    private void ShowHud(in HudState state)
    {
        if (!_hudWritten || _hud != state)
        {
            _hud = state;
            _hudText = HudText.Sidebar(state);
            _hudWritten = true;
        }
        if (overlay is null)
            return;
        overlay.Mirror = _hudText;
        // The page that covers the window says more. Behind it, a hold would fade out over the first picture of the world.
        if (overlay.Interface is not { } shown || Loading is not null)
            return;
        var waits = state.Hold?.IsExclusive == true;
        var look = AudioSettings.Look;
        // No frame follows while the game waits, so nothing could finish a transition.
        shown.SetHud(_hudDisplay.Update(state, look.Hud, reducedMotion: waits || look.ReducedMotion, Environment.TickCount64));
        if (waits)
            shown.SetCompass(default);
    }

    /// <summary>Shows why the world stands still. The next frame on foot ends it.</summary>
    private void ShowHold(HudHold hold) => ShowHud(_hud with { Hold = hold });

    /// <summary>The page that covers the window until the world is there for the first time.</summary>
    internal LoadingState? Loading { get; set; }

    /// <param name="step">What happens now, or null when the world is there. Later holds of the game have their own words.</param>
    private void ShowLoading(string? step)
    {
        if (Loading is not { } loading || overlay?.Interface is not { } shown)
            return;
        Loading = step is null ? null : loading with { Step = step };
        shown.SetLoading(Loading);
        shown.Publish();
    }

    /// <summary>Turns the compass with the camera of the next frame. The places are those of the last state.</summary>
    private void ShowCompass(PlanetWalkState state)
    {
        if (overlay?.Interface is not { } shown)
            return;
        var bearing = new CompassBearing(Point(state.Position), Point(ReadLookDirection(state)));
        CompassMarker? home = null, waypoint = null, bundle = null, mark = null;
        foreach (ref readonly var place in _hud.Places.Span)
        {
            var marker = place.Position is { } position ? bearing.Measure(place.Name, new(position.X, position.Y, position.Z)) : new(place.Name, null);
            switch (place.Kind)
            {
                case HudPlaceKind.Home: home = marker; break;
                case HudPlaceKind.Waypoint: waypoint = marker; break;
                case HudPlaceKind.Bundle: bundle = marker; break;
                default: mark = marker; break;
            }
        }
        shown.SetCompass(new(bearing.Heading, bearing.Letters, home, waypoint, bundle, mark));
        shown.Publish();

        static GlobePoint Point(PlanetVector vector) => new(vector.X, vector.Y, vector.Z);
    }

    private HudVitals ReadVitals(CaveInventory? inventory, PlanetVector foot, long now)
    {
        var life = inventory?.Life.State ?? SurvivalState.Healthy;
        var vitals = HudSurvival.Read(life, _breath, IsUnderWater(foot), _airTemperature, _waterTemperature);
        return vitals with
        {
            Health = vitals.Health with { Trend = _healthTrend.Observe(life.Health, now) },
            Warmth = vitals.Warmth with { Trend = _warmthTrend.Observe(life.Warmth, now) },
            Air = vitals.Air with { Trend = _airTrend.Observe(vitals.Air.Value, now) },
        };
    }

    private HudHold? ReadHold(VolumeQueryStatus? status, bool loadHeld)
    {
        var kind = loadHeld ? HudHoldKind.Overload : _caveExitWaypoint >= 0 ? HudHoldKind.Climb : HudHoldKind.Terrain;
        if (kind == HudHoldKind.Terrain && status is null)
            return null;
        var key = (kind, kind == HudHoldKind.Terrain ? status!.Value : default, Keys);
        return _holdMemo.TryGet(key, out var known) ? known : _holdMemo.Set(key, kind switch
        {
            HudHoldKind.Overload => new(kind, "Movement held by carried load", $"{Keys.Name(GameKey.Inventory)} inventory"),
            HudHoldKind.Climb => new(kind, ActiveCaveClimbHint!),
            _ => new(kind, "Movement held", status.ToString()),
        });
    }

    private HudCarried ReadCarried(CaveInventory? inventory)
    {
        if (inventory is null)
            return default;
        var key = (inventory, HasCoal);
        return _carriedMemo.TryGet(key, out var known) ? known
            : _carriedMemo.Set(key, new(CaveOre, HasCoal ? CarriedCoal : null, CarriedStone));
    }

    private HudGuide? GuideSwimmer(PlanetVector foot)
    {
        if (_breath.Used != 0)
            return _risingMemo.TryGet(Keys, out var rising) ? rising : _risingMemo.Set(Keys, new(HudGuideKind.Swimming, [Rise()]));
        if (WaterDepth(foot) <= ReferenceSwimming.FloatMeters - .1 || _footing)
            return null;
        return _swimmingMemo.TryGet(Keys, out var known) ? known : _swimmingMemo.Set(Keys, new(HudGuideKind.Swimming,
            [new(HudActionKind.Dive, Keys.Name(GameKey.Second), "dive"), Rise()]));

        HudAction Rise() => new(HudActionKind.Rise, Keys.Name(GameKey.Climb), "rise");
    }

    /// <summary>Ground with the keys that change it. Only a cave world names fill and scan beside it.</summary>
    private HudTarget GroundTarget(string name, HudTargetKind kind)
    {
        var sizes = ReadInventory()?.Items.HasDigModule == true && Keys[GameKey.HoleSize] != InputControl.None;
        var key = (name, kind, Keys, sizes, _smallHole);
        if (_groundMemo.TryGet(key, out var known))
            return known;
        List<HudAction> actions = [new(HudActionKind.Mine, Keys.Name(GameKey.Dig), "mine")];
        if (sizes)
            actions.Add(new(HudActionKind.HoleSize, Keys.Name(GameKey.HoleSize), _smallHole ? "large hole" : "small hole"));
        if (cave is not null)
            actions.AddRange([new(HudActionKind.Fill, Keys.Name(GameKey.Fill), "fill"), new(HudActionKind.Scan, Keys.Name(GameKey.Scan), "scan")]);
        return _groundMemo.Set(key, new(kind, name, new([.. actions])));
    }
}
