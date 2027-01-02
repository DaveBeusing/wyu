using System.Collections;
using System.Runtime.CompilerServices;

namespace WorldsYetUnseen.Interface;

/// <summary>What the display shows in one frame. It holds values and words, never how they look. Two equal states show the same,
/// so a view that compares them draws nothing twice. It knows neither the engine nor the rules of the game.</summary>
/// <param name="World">Name of the world.</param>
/// <param name="Hold">Why the player cannot walk freely, or null.</param>
/// <param name="Target">What the player aims at, or null.</param>
/// <param name="Guide">Advice about the place where the player is, or null.</param>
/// <param name="Notices">At most <see cref="HudNotices.Shown"/>, the most important first.</param>
/// <param name="Latest">The newest notice, also when more important ones come before it.</param>
/// <param name="Build">The open building strip, or null.</param>
public readonly record struct HudState(string World, HudVitals Vitals, HudHold? Hold = null, HudTarget? Target = null,
    HudGuide? Guide = null, HudTool Tool = default, HudLoad Load = default, HudCarried Carried = default,
    HudList<HudNotice> Notices = default, HudNotice? Latest = null, HudList<HudPlace> Places = default, HudBuild? Build = null);

/// <summary>How urgent a value is. The rules of the game decide it, never the display.</summary>
public enum HudLevel { Normal, Notable, Warning, Danger }

public enum HudTrend { Steady, Rising, Falling }

/// <summary>What costs health now.</summary>
[Flags]
public enum HudHarm { None = 0, Cold = 1, Heat = 2, NoAir = 4 }

public readonly record struct HudVital(int Value, HudLevel Level, HudTrend Trend = HudTrend.Steady);

/// <param name="Health">From 0 to 100.</param>
/// <param name="Warmth">From -100 (hypothermia) over 0 to 100 (heat stroke). Rising means warmer.</param>
/// <param name="Air">Seconds of breath.</param>
/// <param name="AirSeconds">Seconds of a full breath.</param>
/// <param name="Celsius">Temperature of the water, or else of the air, once it is known.</param>
public readonly record struct HudVitals(HudVital Health, HudVital Warmth, HudVital Air, HudHarm Harm = HudHarm.None,
    int? Celsius = null, bool InWater = false, int AirSeconds = 60);

/// <summary>Turns a value that changes about once in a second into a direction. It is steady after a pause without a change.</summary>
public struct HudTrendMeter
{
    public const long PauseMilliseconds = 1_500;
    private int? _value;
    private long _changed;
    private HudTrend _trend;

    public HudTrend Observe(int value, long now)
    {
        if (_value is { } before && value != before)
            (_trend, _changed) = (value > before ? HudTrend.Rising : HudTrend.Falling, now);
        else if (now - _changed >= PauseMilliseconds)
            _trend = HudTrend.Steady;
        _value = value;
        return _trend;
    }
}

public enum HudHoldKind { Terrain, Overload, Climb, Construction, Loading }

/// <param name="Title">What happens, in one line.</param>
/// <param name="Details">The reason or the next step, or null.</param>
public sealed record HudHold(HudHoldKind Kind, string Title, string? Details = null)
{
    /// <summary>The world stands still and nothing else is shown.</summary>
    public bool IsExclusive => Kind is HudHoldKind.Construction or HudHoldKind.Loading;
}

public enum HudActionKind
{
    Use, Take, Mine, HoleSize, Fill, Scan, Dive, Rise, Menu, Save, SaveAndLeave, Place, Dismantle, Cable, Turn, Snap, NewGrid, Other, Close, Confirm, Cancel
}

/// <param name="Key">Name of the key or keys.</param>
public readonly record struct HudAction(HudActionKind Kind, string Key, string Label);

/// <summary>Ground is terrain without anything special. With OutOfReach the name says where to aim.</summary>
public enum HudTargetKind { Device, Bed, Deposit, Ground, OutOfReach }

/// <param name="Details">Everything about the target as text.</param>
/// <param name="Reading">The same as values for a view that draws them, or null.</param>
public sealed record HudTarget(HudTargetKind Kind, string Name, HudList<HudAction> Actions, string? Details = null, HudReading? Reading = null);

/// <summary>One value of a device. A name that is empty leaves its place free.</summary>
/// <param name="Name">Short name in capitals.</param>
/// <param name="Value">Filled part from 0 to 1.</param>
public readonly record struct HudBar(string Name, string Number, float Value, HudLevel Level = HudLevel.Normal);

/// <param name="Bars">Two belong in a row.</param>
/// <param name="State">What the device does now, or null.</param>
/// <param name="Warning">What is missing, or null.</param>
public sealed record HudReading(HudList<HudBar> Bars, string? State = null, string? Warning = null);

public enum HudGuideKind { Swimming, CaveMouth, CaveExit }

public sealed record HudGuide(HudGuideKind Kind, HudList<HudAction> Actions, string? Text = null);

public enum HudToolKind { Dig, Build }

/// <param name="HoleSide">Points along one side of the next hole.</param>
/// <param name="Item">The chosen block, or the material for filling, or null where the ground decides.</param>
public readonly record struct HudTool(HudToolKind Kind, int HoleSide, string? Item);

/// <summary>Weight in grams and volume in millilitres. A warning slows the player down, a danger holds the player.</summary>
public readonly record struct HudLoad(long Weight, long WeightCapacity, long Volume, long VolumeCapacity, HudLevel Level);

/// <param name="Coal">Null in a world without coal.</param>
public readonly record struct HudCarried(int Ore, int? Coal, int Stone);

/// <summary>One material of the chosen block.</summary>
/// <param name="Carried">All that the player carries of it.</param>
public readonly record struct HudCost(string Item, int Needed, int Carried)
{
    public int Missing => Math.Max(0, Needed - Carried);
}

/// <param name="Name">Short name for a narrow place.</param>
/// <param name="Affordable">How many of them the carried material pays for.</param>
public readonly record struct HudBlock(Icon Icon, string Key, string Name, int Affordable);

/// <summary>What must be confirmed before anything happens.</summary>
public sealed record HudQuestion(string Title, string Details, HudList<HudAction> Actions);

/// <summary>The open building strip.</summary>
/// <param name="Name">The chosen block.</param>
/// <param name="Chosen">Its place in the blocks.</param>
/// <param name="Ready">The preview can be placed.</param>
/// <param name="Reason">Why the preview can or cannot be placed, or null while nothing is known.</param>
/// <param name="Cable">How to go on with a started cable, or null.</param>
/// <param name="Question">Takes the place of everything else, or null.</param>
public sealed record HudBuild(string Name, int Chosen, HudList<HudCost> Cost, bool Snap, bool Ready, string? Reason, string? Cable,
    HudList<HudBlock> Blocks, HudList<HudAction> Actions, HudQuestion? Question = null);

public enum HudPlaceKind { Bundle, Home, Waypoint, Mark }

/// <summary>A place on the planet in metres from its centre.</summary>
public readonly record struct HudPoint(double X, double Y, double Z);

/// <summary>A place that the player is led to. Out of range only its name is known.</summary>
/// <param name="Meters">Direct distance, or null out of range.</param>
/// <param name="Altitude">Height above the player in metres, negative below.</param>
/// <param name="Degrees">Angle from the view, positive to the right. Null where no direction exists, such as straight below.</param>
/// <param name="Direction">The direction in words, or null at the place.</param>
/// <param name="Position">For a display that follows the camera of each frame. Null out of range.</param>
public readonly record struct HudPlace(HudPlaceKind Kind, string Name, double? Meters = null, double Altitude = 0,
    double? Degrees = null, string? Direction = null, HudPoint? Position = null);

/// <summary>An immutable list that is equal to another one with the same content.</summary>
[CollectionBuilder(typeof(HudList), nameof(HudList.Create))]
public readonly struct HudList<T>(T[]? items) : IEquatable<HudList<T>>, IEnumerable<T> where T : IEquatable<T>
{
    private readonly T[]? _items = items;

    public int Count => _items?.Length ?? 0;
    public T this[int index] => (_items ?? [])[index];
    public ReadOnlySpan<T> Span => _items;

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

public static class HudList
{
    public static HudList<T> Create<T>(ReadOnlySpan<T> items) where T : IEquatable<T> => new(items.IsEmpty ? null : items.ToArray());
}
