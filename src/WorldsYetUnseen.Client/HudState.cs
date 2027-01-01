using System.Collections;
using System.Runtime.CompilerServices;

namespace WorldsYetUnseen.Client;

/// <summary>What the display shows in one frame. It holds values and words, never how they look. Two equal states show the same,
/// so a view that compares them draws nothing twice. It knows neither the engine nor the rules of the game.</summary>
/// <param name="World">Name of the world.</param>
/// <param name="Hold">Why the player cannot walk freely, or null.</param>
/// <param name="Target">What the player aims at, or null.</param>
/// <param name="Guide">Advice about the place where the player is, or null.</param>
/// <param name="Notices">At most <see cref="HudNotices.Shown"/>, the most important first.</param>
/// <param name="Latest">The newest notice, also when more important ones come before it.</param>
/// <param name="Panel">Text of the open building panel. It includes the newest notice.</param>
internal readonly record struct HudState(string World, HudVitals Vitals, HudHold? Hold = null, HudTarget? Target = null,
    HudGuide? Guide = null, HudTool Tool = default, HudLoad Load = default, HudCarried Carried = default,
    HudList<HudNotice> Notices = default, HudNotice? Latest = null, HudList<HudPlace> Places = default, string? Panel = null);

/// <summary>How urgent a value is. The rules of the game decide it, never the display.</summary>
internal enum HudLevel { Normal, Notable, Warning, Danger }

internal enum HudTrend { Steady, Rising, Falling }

/// <summary>What costs health now.</summary>
[Flags]
internal enum HudHarm { None = 0, Cold = 1, Heat = 2, NoAir = 4 }

internal readonly record struct HudVital(int Value, HudLevel Level, HudTrend Trend = HudTrend.Steady);

/// <param name="Health">From 0 to 100.</param>
/// <param name="Warmth">From -100 (hypothermia) over 0 to 100 (heat stroke). Rising means warmer.</param>
/// <param name="Air">Seconds of breath.</param>
/// <param name="Celsius">Temperature of the water, or else of the air, once it is known.</param>
internal readonly record struct HudVitals(HudVital Health, HudVital Warmth, HudVital Air, HudHarm Harm = HudHarm.None,
    int? Celsius = null, bool InWater = false);

/// <summary>Turns a value that changes about once in a second into a direction. It is steady after a pause without a change.</summary>
internal struct HudTrendMeter
{
    internal const long PauseMilliseconds = 1_500;
    private int? _value;
    private long _changed;
    private HudTrend _trend;

    internal HudTrend Observe(int value, long now)
    {
        if (_value is { } before && value != before)
            (_trend, _changed) = (value > before ? HudTrend.Rising : HudTrend.Falling, now);
        else if (now - _changed >= PauseMilliseconds)
            _trend = HudTrend.Steady;
        _value = value;
        return _trend;
    }
}

internal enum HudHoldKind { Terrain, Overload, Climb, Construction, Loading }

/// <param name="Title">What happens, in one line.</param>
/// <param name="Details">The reason or the next step, or null.</param>
internal sealed record HudHold(HudHoldKind Kind, string Title, string? Details = null)
{
    /// <summary>The world stands still and nothing else is shown.</summary>
    internal bool IsExclusive => Kind is HudHoldKind.Construction or HudHoldKind.Loading;
}

internal enum HudActionKind { Use, Take, Mine, HoleSize, Fill, Scan, Dive, Rise, Menu, Save, SaveAndLeave }

/// <param name="Key">Name of the key or keys.</param>
internal readonly record struct HudAction(HudActionKind Kind, string Key, string Label);

/// <summary>Ground is terrain without anything special. With OutOfReach the name says where to aim.</summary>
internal enum HudTargetKind { Device, Bed, Deposit, Ground, OutOfReach }

internal sealed record HudTarget(HudTargetKind Kind, string Name, HudList<HudAction> Actions, string? Details = null);

internal enum HudGuideKind { Swimming, CaveMouth, CaveExit }

internal sealed record HudGuide(HudGuideKind Kind, HudList<HudAction> Actions, string? Text = null);

internal enum HudToolKind { Dig, Build }

/// <param name="HoleSide">Points along one side of the next hole.</param>
/// <param name="Item">The chosen block, or the material for filling, or null where the ground decides.</param>
internal readonly record struct HudTool(HudToolKind Kind, int HoleSide, string? Item);

/// <summary>Weight in grams and volume in millilitres. A warning slows the player down, a danger holds the player.</summary>
internal readonly record struct HudLoad(long Weight, long WeightCapacity, long Volume, long VolumeCapacity, HudLevel Level);

/// <param name="Coal">Null in a world without coal.</param>
internal readonly record struct HudCarried(int Ore, int? Coal, int Stone);

internal enum HudPlaceKind { Bundle, Home, Waypoint, Mark }

/// <summary>A place on the planet in metres from its centre.</summary>
internal readonly record struct HudPoint(double X, double Y, double Z);

/// <summary>A place that the player is led to. Out of range only its name is known.</summary>
/// <param name="Meters">Direct distance, or null out of range.</param>
/// <param name="Altitude">Height above the player in metres, negative below.</param>
/// <param name="Degrees">Angle from the view, positive to the right. Null where no direction exists, such as straight below.</param>
/// <param name="Direction">The direction in words, or null at the place.</param>
/// <param name="Position">For a display that follows the camera of each frame. Null out of range.</param>
internal readonly record struct HudPlace(HudPlaceKind Kind, string Name, double? Meters = null, double Altitude = 0,
    double? Degrees = null, string? Direction = null, HudPoint? Position = null);

/// <summary>An immutable list that is equal to another one with the same content.</summary>
[CollectionBuilder(typeof(HudList), nameof(HudList.Create))]
internal readonly struct HudList<T>(T[]? items) : IEquatable<HudList<T>>, IEnumerable<T> where T : IEquatable<T>
{
    private readonly T[]? _items = items;

    internal int Count => _items?.Length ?? 0;
    internal T this[int index] => (_items ?? [])[index];
    internal ReadOnlySpan<T> Span => _items;

    public bool Equals(HudList<T> other) => ReferenceEquals(_items, other._items) || Span.SequenceEqual(other.Span);
    public static bool operator ==(HudList<T> left, HudList<T> right) => left.Equals(right);
    public static bool operator !=(HudList<T> left, HudList<T> right) => !left.Equals(right);
    public override bool Equals(object? obj) => obj is HudList<T> other && Equals(other);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in Span)
            hash.Add(item);
        return hash.ToHashCode();
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal static class HudList
{
    internal static HudList<T> Create<T>(ReadOnlySpan<T> items) where T : IEquatable<T> => new(items.IsEmpty ? null : items.ToArray());
}

/// <summary>Keeps the last value until its key changes, so an unchanged display builds no new text.</summary>
internal struct HudMemo<TKey, TValue> where TKey : IEquatable<TKey>
{
    private bool _known;
    private TKey _key;
    private TValue _value;

    internal readonly bool TryGet(TKey key, out TValue value)
    {
        value = _value;
        return _known && _key.Equals(key);
    }

    internal TValue Set(TKey key, TValue value)
    {
        (_known, _key, _value) = (true, key, value);
        return value;
    }
}
