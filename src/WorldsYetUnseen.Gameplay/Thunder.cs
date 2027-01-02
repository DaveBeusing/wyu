using Groundwork.Voxels;
using static WorldsYetUnseen.Gameplay.ConstructionMath;

namespace WorldsYetUnseen.Gameplay;

/// <summary>The sound front of a bolt that just reached the listener.</summary>
/// <param name="Source">The point of the bolt that is nearest to the listener.</param>
public readonly record struct ThunderClap(LightningStrike Strike, PlanetVector Source, double DistanceMeters);

/// <summary>Loudness of the three thunder sounds from 0 to 1.</summary>
public readonly record struct ThunderMix(float Crack, float Roll, float Rumble);

/// <summary>Follows the bolts around one listener and tells when their thunder arrives. Everything in it comes back from the
/// weather clock, so a loaded game hears the thunder of a bolt from before the save.</summary>
/// <param name="background">Searches each bolt on a worker thread, one period before it can strike. Otherwise <see cref="Update"/> does it.</param>
public sealed class Thunder(ReferenceLightning lightning, bool background = true)
{
    public const double SpeedOfSound = 343;
    /// <summary>Real thunder carries ten times farther. The sky of this world is scaled down even more.</summary>
    public const double AudibleMeters = 1500;
    private const ulong LongestDelayTicks = (ulong)(AudibleMeters / SpeedOfSound * 60) + 1;
    // Bolts that can still be on their way, those of the current period and those of the next one.
    private const int Capacity = (int)(LongestDelayTicks / ReferenceLightning.PeriodTicks) + 3;
    private readonly Bolt[] _bolts = new Bolt[Capacity];
    private ulong _tick, _firstTick, _nextPeriod;
    private bool _running;

    private struct Bolt
    {
        public Task<LightningStrike?>? Search;
        // The thunder of a bolt from before the first tick can have passed already. That is decided once.
        public bool Seen, Heard;
    }

    /// <summary>Whether a bolt has struck whose thunder is still on its way.</summary>
    public bool Pending { get; private set; }

    /// <summary>Whether a worker still searches a bolt. The game does not wait for it.</summary>
    public bool Searching => Array.Exists(_bolts, static bolt => bolt.Search is { IsCompleted: false });

    /// <summary>Call once per tick of the weather clock. A jump of the clock starts again with the bolts before it.</summary>
    /// <returns>The thunder that arrives now. Two in one tick are rare, and the second follows a tick later.</returns>
    public ThunderClap? Update(ulong tick, PlanetVector listener)
    {
        if (!_running || tick != _tick + 1 && tick != _tick)
        {
            Array.Clear(_bolts);
            (_running, _firstTick) = (true, tick);
            _nextPeriod = (tick > LongestDelayTicks ? tick - LongestDelayTicks : 0) / ReferenceLightning.PeriodTicks;
        }
        _tick = tick;
        for (; _nextPeriod <= tick / ReferenceLightning.PeriodTicks + 1; _nextPeriod++)
            _bolts[_nextPeriod % Capacity] = new() { Search = Find(_nextPeriod, listener) };
        ThunderClap? arrived = null;
        Pending = false;
        foreach (ref var bolt in _bolts.AsSpan())
        {
            // A failed search is a bug in the rules, so its exception reaches the game here.
            if (bolt.Heard || bolt.Search is not { IsCompleted: true, Result: { } strike } || strike.Tick > tick)
                continue;
            var source = Nearest(strike, listener);
            var distance = Length(Subtract(source, listener));
            var passed = !bolt.Seen && strike.Tick < _firstTick && Front(strike, _firstTick - 1) >= distance;
            bolt.Seen = true;
            var front = Front(strike, tick);
            if (passed || front > AudibleMeters + SpeedOfSound / 60)
                bolt.Heard = true;
            else if (arrived is null && front >= distance)
            {
                bolt.Heard = true;
                if (distance < AudibleMeters)
                    arrived = new(strike, source, distance);
            }
            else
                Pending = true;
        }
        return arrived;
    }

    private Task<LightningStrike?> Find(ulong period, PlanetVector listener) =>
        background ? Task.Run(() => lightning.Find(period, listener)) : Task.FromResult(lightning.Find(period, listener));

    /// <summary>Near thunder is a sharp crack before a roll. Distance and rock take the high sounds first, which leaves a low rumble.</summary>
    /// <param name="enclosure">0 in the open, 1 deep in a cave or under water.</param>
    public static ThunderMix Mix(double distanceMeters, float enclosure)
    {
        if (!float.IsFinite(enclosure) || enclosure is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(enclosure));
        if (!(distanceMeters >= 0))
            throw new ArgumentOutOfRangeException(nameof(distanceMeters));
        var open = 1 - enclosure;
        var loud = (float)Math.Max(0, 1 - distanceMeters / AudibleMeters);
        var near = open * Smooth(1 - (distanceMeters - 250) / 600);
        return new(open * Smooth(1 - distanceMeters / 450), near * loud, (1 - near) * loud * (1 - .5f * enclosure));
    }

    private static double Front(in LightningStrike strike, ulong tick) => (tick - strike.Tick) * (SpeedOfSound / 60);

    private static PlanetVector Nearest(in LightningStrike strike, PlanetVector listener)
    {
        var way = Subtract(strike.End, strike.Start);
        var part = Math.Clamp(Dot(Subtract(listener, strike.Start), way) / Dot(way, way), 0, 1);
        return Subtract(strike.Start, Scale(way, -part));
    }

    private static float Smooth(double value)
    {
        var t = Math.Clamp((float)value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
