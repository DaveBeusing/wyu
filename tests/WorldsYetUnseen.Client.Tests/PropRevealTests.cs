using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests;

internal static class PropRevealTests
{
    internal static void WavesReachEveryCellOnTime()
    {
        var clock = new Clock();
        var reveal = new PropReveal(clock);
        // Time before the first placement is ready does not count.
        clock.Now = TimeSpan.FromSeconds(5);
        var previous = 0;
        for (var wave = 1; wave <= PropReveal.Waves; wave++)
        {
            var due = reveal.Due(128);
            Require(due > previous && due - previous <= 11, $"wave {wave} shows {due - previous} cells");
            clock.Now += PropReveal.Interval - TimeSpan.FromTicks(1);
            Require(reveal.Due(128) == due, $"wave {wave} ended early");
            clock.Now += TimeSpan.FromTicks(1);
            previous = due;
        }
        Require(previous == 128, "the last wave left cells out");
        Require(PropReveal.Interval * (PropReveal.Waves - 1) <= TimeSpan.FromMilliseconds(700), "the reveal outlasts the descent");
    }

    internal static void LongFrameShowsMissedWavesAtOnce()
    {
        var clock = new Clock();
        var reveal = new PropReveal(clock);
        var first = reveal.Due(128);
        clock.Now = PropReveal.Interval * 5;
        Require(first == 11 && reveal.Due(128) == 64, "missed waves were lost");
        clock.Now = TimeSpan.FromHours(1);
        Require(reveal.Due(128) == 128, "a late frame left cells out");
    }

    internal static void SmallPlacementsKeepTheirOrder()
    {
        var clock = new Clock();
        var reveal = new PropReveal(clock);
        var previous = 0;
        for (var wave = 1; wave <= PropReveal.Waves; wave++)
        {
            var due = reveal.Due(5);
            Require(due >= Math.Max(1, previous) && due <= 5, "a small placement went backwards");
            previous = due;
            clock.Now += PropReveal.Interval;
        }
        Require(previous == 5, "a small placement stayed incomplete");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Clock : TimeProvider
    {
        internal TimeSpan Now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.Ticks;
    }
}
