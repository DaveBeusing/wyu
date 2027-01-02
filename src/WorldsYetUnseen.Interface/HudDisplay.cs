namespace WorldsYetUnseen.Interface;

/// <summary>The HUD setting. Warnings about lost health stay in every mode.</summary>
public enum HudMode
{
    /// <summary>Everything appears when it matters.</summary>
    Contextual,
    Always,
    /// <summary>The reticle, refused actions, warnings and lost health.</summary>
    Essential
}

/// <summary>A part of the HUD while it is there, also while it still fades out.</summary>
public readonly record struct HudPart<T>(T? Value, float Opacity) where T : IEquatable<T>
{
    public bool IsVisible => Opacity > 0;
}

/// <summary>Items that came into the pack within a short time.</summary>
public readonly record struct HudGain(int Ore, int Coal, int Stone)
{
    public bool IsEmpty => this == default;
}

/// <param name="Name">Short name of the state, such as HYPOTHERMIA.</param>
/// <param name="Unit">Stands behind the number, or is empty.</param>
/// <param name="Segments">Filled segments out of <see cref="HudDisplay.Segments"/>.</param>
/// <param name="Note">The cause or a next step, or null.</param>
/// <param name="Pulse">From 1 to 0 once after a danger begins.</param>
public readonly record struct HudGauge(Icon Icon, string Name, int Value, string Unit, int Segments, HudLevel Level, HudTrend Trend,
    HudHarm Harm, string? Note, float Pulse);

/// <summary>What the HUD draws now. Equal frames look the same.</summary>
/// <param name="State">The whole state, for the text.</param>
/// <param name="Refusal">Why the last action did not work. It takes the place of the target.</param>
/// <param name="Notices">Opacity of each notice of the state, in its order.</param>
public readonly record struct HudFrame(HudState State, HudPart<HudGauge> Health, HudPart<HudGauge> Warmth, HudPart<HudGauge> Air,
    HudPart<HudTarget> Target, HudPart<HudNotice> Refusal, HudPart<HudHold> Hold, HudPart<HudGuide> Guide,
    (float First, float Second, float Third) Notices, float Tool, HudPart<HudGain> Gain, HudPart<HudBuild> Build);

/// <summary>Decides when each part of the HUD appears and leaves. The caller gives the time in milliseconds, and calls
/// <see cref="Reset"/> or takes a new display for each session, because two worlds can have the same name.</summary>
public sealed class HudDisplay
{
    public const int Segments = 10;
    /// <summary>How long a tool, a load or a gain stays after its last change.</summary>
    public const long ChangeMilliseconds = 4_000;
    /// <summary>A step against a wall is held for single frames. That needs no words.</summary>
    public const long HoldDelayMilliseconds = 300;
    public const long PulseMilliseconds = 600;

    private Fader<HudGauge> _health, _warmth, _air;
    private Fader<HudTarget> _target;
    private Fader<HudHold> _hold;
    private Fader<HudGuide> _guide;
    private Fader<HudGain> _gain;
    private Fader<HudBuild> _build;
    private Fader<bool> _tool;
    private readonly Fader<HudNotice>[] _notices = new Fader<HudNotice>[Enum.GetValues<HudTopic>().Length];
    private (long Number, HudTargetKind? Kind, string? Name, bool Moved) _refusal;
    private HudTarget? _lastTarget;
    private HudGuide? _lastGuide;
    private Pulse _healthPulse, _warmthPulse, _airPulse;
    private (HudTool Tool, HudLoad Load, HudCarried Carried)? _pack;
    private long _packChanged, _gained, _held, _guided;
    private HudGain _collected;
    private HudGuideKind? _guideKind;
    private bool _guideWaits;
    private string? _world;

    public HudFrame Update(in HudState state, HudMode mode, bool reducedMotion, long now)
    {
        if (_world != state.World)
            Begin(state.World, now);
        // A step against a wall leaves the advice out of the state, and for a moment also the ground. Neither has changed.
        if (state.Hold is not { Kind: HudHoldKind.Terrain })
            _held = now;
        var touching = state.Hold is { Kind: HudHoldKind.Terrain } && now - _held < HoldDelayMilliseconds;
        var advice = _lastGuide = state.Guide ?? (state.Hold is { Kind: HudHoldKind.Terrain } ? _lastGuide : null);
        var seen = _lastTarget = state.Target ?? (touching && _lastTarget is { Kind: HudTargetKind.Ground or HudTargetKind.Deposit } ? _lastTarget : null);
        var exclusive = state.Hold?.IsExclusive == true;
        var vitals = state.Vitals;
        var harm = vitals.Harm;

        var health = new HudGauge(Icon.Health, "HEALTH", vitals.Health.Value, "", Filled(vitals.Health.Value, 100), vitals.Health.Level,
            vitals.Health.Trend, harm, Cause(harm), _healthPulse.Observe(vitals.Health.Level, reducedMotion, now));
        var cold = vitals.Warmth.Value < 0;
        var warmth = new HudGauge(Icon.Warmth, vitals.Warmth.Level == HudLevel.Normal ? "WARMTH" : (cold, vitals.Warmth.Level == HudLevel.Danger) switch
            {
                (true, false) => "COLD",
                (true, true) => "HYPOTHERMIA",
                (false, false) => "HEAT",
                _ => "HEAT STROKE",
            }, Math.Abs(vitals.Warmth.Value), "", Filled(Math.Abs(vitals.Warmth.Value), 100), vitals.Warmth.Level, Away(vitals.Warmth.Trend, cold),
            cold ? HudHarm.Cold : HudHarm.Heat, _felt.Read(vitals.Celsius, vitals.InWater), _warmthPulse.Observe(vitals.Warmth.Level, reducedMotion, now));
        var air = new HudGauge(Icon.Air, vitals.Air.Level == HudLevel.Danger ? "NO AIR" : "AIR", vitals.Air.Value, "s",
            Filled(vitals.Air.Value, vitals.AirSeconds), vitals.Air.Level, vitals.Air.Trend, HudHarm.NoAir,
            vitals.Air.Level >= HudLevel.Warning ? _rise.Read(advice) : null, _airPulse.Observe(vitals.Air.Level, reducedMotion, now));

        ObservePack(state, now);
        var toolShown = state.Load.Level != HudLevel.Normal || _packChanged != 0 && now - _packChanged < ChangeMilliseconds;
        if (now - _gained >= ChangeMilliseconds)
            _collected = default;

        var hold = touching ? null : state.Hold;
        if (_guideKind != advice?.Kind)
            (_guideKind, _guided, _guideWaits) = (advice?.Kind, now, true);
        // The notices of the start can take all the room. The time of the advice begins when they have left.
        if (_guideWaits && (_guideWaits = exclusive || state.Notices.Count > 0))
            _guided = now;
        var guide = advice is { } place && (mode == HudMode.Always || place.Kind == HudGuideKind.Swimming || !_guideWaits && now - _guided < ChangeMilliseconds) ? place : null;
        var target = seen is { } aim && (mode == HudMode.Always || aim.Kind is not (HudTargetKind.Ground or HudTargetKind.OutOfReach)) ? aim : null;
        var quiet = exclusive || mode == HudMode.Essential;
        var refusal = exclusive ? null : StayAtItsTarget(FindRefusal(state), seen);
        FadeNotices(state, refusal, reducedMotion, now);

        return new(state,
            _health.Show(!exclusive && (Matters(vitals.Health, mode) || harm != HudHarm.None || vitals.Health.Trend == HudTrend.Falling), health, reducedMotion, now),
            _warmth.Show(!exclusive && Matters(vitals.Warmth, mode), warmth, reducedMotion, now),
            _air.Show(!exclusive && Matters(vitals.Air, mode), air, reducedMotion, now),
            _target.Show(!quiet && target is not null, target, reducedMotion, now),
            new(refusal, refusal is null ? 0 : _notices[(int)refusal.Topic].Opacity),
            _hold.Show(hold is not null, hold, reducedMotion, now),
            _guide.Show(!quiet && guide is not null, guide, reducedMotion, now),
            (Read(state.Notices, 0), Read(state.Notices, 1), Read(state.Notices, 2)),
            _tool.Show(!exclusive && (mode == HudMode.Always || toolShown && (mode != HudMode.Essential || state.Load.Level != HudLevel.Normal)), true, reducedMotion, now).Opacity,
            _gain.Show(!quiet && !_collected.IsEmpty, _collected, reducedMotion, now),
            _build.Show(!exclusive && state.Build is not null, state.Build, reducedMotion, now));

        float Read(HudList<HudNotice> notices, int index) =>
            exclusive || index >= notices.Count || notices[index] == refusal || mode == HudMode.Essential && notices[index].Severity == HudSeverity.Hint
                ? 0 : _notices[(int)notices[index].Topic].Opacity;
    }

    private FeltMemo _felt;
    private RiseMemo _rise;

    /// <summary>Forgets everything. The next state is the first one of a session, and nothing that it brings along is a change.</summary>
    public void Reset() => _world = null;

    private void Begin(string world, long now)
    {
        _world = world;
        (_health, _warmth, _air, _target, _hold, _guide, _gain, _tool, _build) = (default, default, default, default, default, default, default, default, default);
        (_healthPulse, _warmthPulse, _airPulse) = (default, default, default);
        (_pack, _packChanged, _collected, _guideKind, _held) = (null, 0, default, null, now);
        (_refusal, _lastTarget, _lastGuide) = (default, null, null);
        Array.Clear(_notices);
    }

    /// <summary>A refusal belongs to what the player aimed at. In front of another device or bed it moves to the other notices.</summary>
    private HudNotice? StayAtItsTarget(HudNotice? refusal, HudTarget? target)
    {
        if (refusal is null)
            return null;
        var thing = target is { Kind: HudTargetKind.Device or HudTargetKind.Bed } ? target : null;
        var (kind, name) = (thing?.Kind, thing?.Name);
        if (_refusal.Number != refusal.Number)
            _refusal = (refusal.Number, kind, name, false);
        else if (kind is not null && (kind != _refusal.Kind || name != _refusal.Name))
            _refusal.Moved = true;
        return _refusal.Moved ? null : refusal;
    }

    /// <summary>One opacity for each topic. A notice that replaces another one goes on with it, so quick repeats stay readable.</summary>
    private void FadeNotices(in HudState state, HudNotice? refusal, bool reducedMotion, long now)
    {
        for (var topic = 0; topic < _notices.Length; topic++)
        {
            var notice = refusal is not null && (int)refusal.Topic == topic ? refusal : null;
            foreach (var other in state.Notices.Span)
                if (notice is null && (int)other.Topic == topic)
                    notice = other;
            var left = notice is null ? 0 : notice.Until - now;
            _notices[topic].Show(left > (reducedMotion ? 0 : (long)Metrics.Leave.TotalMilliseconds), notice, reducedMotion, now);
        }
    }

    private void ObservePack(in HudState state, long now)
    {
        // Without a capacity the pack is not known yet.
        if (state.Load.WeightCapacity == 0)
        {
            _pack = null;
            return;
        }
        var pack = (state.Tool, state.Load, state.Carried);
        if (_pack is { } before && before != pack)
        {
            _packChanged = now;
            var gain = new HudGain(Math.Max(0, pack.Carried.Ore - before.Carried.Ore), Math.Max(0, (pack.Carried.Coal ?? 0) - (before.Carried.Coal ?? 0)),
                Math.Max(0, pack.Carried.Stone - before.Carried.Stone));
            if (!gain.IsEmpty)
            {
                if (now - _gained >= ChangeMilliseconds)
                    _collected = default;
                (_collected, _gained) = (new(_collected.Ore + gain.Ore, _collected.Coal + gain.Coal, _collected.Stone + gain.Stone), now);
            }
        }
        _pack = pack;
    }

    private static bool Matters(HudVital vital, HudMode mode) => mode switch
    {
        HudMode.Always => true,
        HudMode.Essential => vital.Level >= HudLevel.Warning,
        _ => vital.Level != HudLevel.Normal,
    };

    /// <summary>The newest refused action. Trouble that no action caused belongs to the other notices.</summary>
    private static HudNotice? FindRefusal(in HudState state)
    {
        var newest = IsRefusal(state.Latest) ? state.Latest : null;
        foreach (var notice in state.Notices.Span)
            if (IsRefusal(notice) && notice.Number > (newest?.Number ?? 0))
                newest = notice;
        return newest;
    }

    private static bool IsRefusal(HudNotice? notice) => notice is { Severity: HudSeverity.Warning, Topic: HudTopic.Terrain or HudTopic.Scan or
        HudTopic.Movement or HudTopic.Device or HudTopic.Build or HudTopic.Flight };

    /// <summary>A started segment counts, so an empty row always means zero.</summary>
    private static int Filled(int value, int full) => Math.Clamp((int)Math.Ceiling(value * (double)Segments / full), 0, Segments);

    /// <summary>The number grows with the distance from the middle, so the arrow must do the same.</summary>
    private static HudTrend Away(HudTrend trend, bool cold) => !cold || trend == HudTrend.Steady ? trend : trend == HudTrend.Rising ? HudTrend.Falling : HudTrend.Rising;

    private static string? Cause(HudHarm harm) => harm switch
    {
        HudHarm.None => null,
        HudHarm.Cold => "Hypothermia costs health",
        HudHarm.Heat => "Heat stroke costs health",
        HudHarm.NoAir => "No air costs health",
        HudHarm.Cold | HudHarm.NoAir => "No air and hypothermia cost health",
        _ => "No air and heat stroke cost health",
    };

    private struct FeltMemo
    {
        private (int? Celsius, bool InWater) _key;
        private string? _text;

        internal string? Read(int? celsius, bool inWater)
        {
            if (_key != (celsius, inWater))
                (_key, _text) = ((celsius, inWater), celsius is { } felt ? FormattableString.Invariant($"{(inWater ? "Water" : "Air")} {felt} °C") : null);
            return _text;
        }
    }

    private struct RiseMemo
    {
        private string? _key, _text;

        internal string? Read(HudGuide? guide)
        {
            string? key = null;
            if (guide is { Kind: HudGuideKind.Swimming })
                foreach (var action in guide.Actions.Span)
                    if (action.Kind == HudActionKind.Rise)
                        key = action.Key;
            if (_key != key)
                (_key, _text) = (key, key is null ? null : $"Swim up: {key}");
            return _text;
        }
    }

    /// <summary>Starts once with each danger.</summary>
    private struct Pulse
    {
        private bool _danger;
        private long _began;

        internal float Observe(HudLevel level, bool reducedMotion, long now)
        {
            if (level == HudLevel.Danger && !_danger)
                _began = now;
            _danger = level == HudLevel.Danger;
            return !_danger || reducedMotion || now - _began >= PulseMilliseconds ? 0 : 1 - (now - _began) / (float)PulseMilliseconds;
        }
    }

    /// <summary>Keeps the last content until it has faded out.</summary>
    private struct Fader<T> where T : IEquatable<T>
    {
        private T? _value;
        private float _opacity;
        internal readonly float Opacity => _opacity;
        private long _before;

        internal HudPart<T> Show(bool visible, T? value, bool reducedMotion, long now)
        {
            var passed = _before == 0 ? 0 : Math.Max(0, now - _before);
            _before = now;
            if (visible)
                _value = value;
            _opacity = reducedMotion ? visible ? 1 : 0 : visible
                // The first frame already counts, so that an element is never there without being seen.
                ? Math.Min(1, _opacity + (float)(Math.Max(passed, 1) / Metrics.Appear.TotalMilliseconds))
                : Math.Max(0, _opacity - (float)(passed / Metrics.Leave.TotalMilliseconds));
            if (_opacity == 0)
                _value = default;
            return new(_value, _opacity);
        }
    }
}
