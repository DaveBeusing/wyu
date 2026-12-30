namespace WorldsYetUnseen.Client;

/// <summary>Spreads the first placement of a landing over a short time, nearest cells first.</summary>
internal sealed class PropReveal(TimeProvider clock)
{
    // Props appear about one second before touchdown in fair weather, so the last wave must come well before that.
    internal const int Waves = 12;
    // Each wave changes the drawn prop cut. Keep waves several frames apart, because a frame can take a new cut only once.
    internal static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(60);
    private long? _started;

    /// <summary>The number of leading cells that may be visible now. The first call starts the clock.</summary>
    /// <remarks>Time counts, not calls: after a long frame all missed waves are due at once.</remarks>
    internal int Due(int cells)
    {
        _started ??= clock.GetTimestamp();
        var wave = clock.GetElapsedTime(_started.Value).Ticks / Interval.Ticks + 1;
        return wave >= Waves ? cells : (int)((cells * wave + Waves - 1) / Waves);
    }
}
