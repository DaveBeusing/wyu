namespace WorldsYetUnseen.Client;

/// <summary>Decides when the next autosave is due. Times are elapsed session time.</summary>
internal sealed class AutosaveSchedule(TimeSpan start)
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    /// <summary>How long a due autosave waits for the player to stand still before it runs while walking.</summary>
    internal static readonly TimeSpan QuietWait = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);
    /// <summary>Terrain work can refuse a capture for a moment. Asking again every frame would add ticks for nothing.</summary>
    internal static readonly TimeSpan BusyDelay = TimeSpan.FromSeconds(5);

    private TimeSpan _due = start + Interval;
    private TimeSpan _quietUntil = start + Interval + QuietWait;

    internal bool IsDue(TimeSpan now, bool quiet) => now >= _due && (quiet || now >= _quietUntil);

    /// <summary>Restarts the interval after an autosave or a manual save.</summary>
    internal void Saved(TimeSpan now) => (_due, _quietUntil) = (now + Interval, now + Interval + QuietWait);

    /// <summary>Retries later. An attempt that already waited for a quiet moment does not wait again.</summary>
    internal void Postpone(TimeSpan now, TimeSpan delay) => _due = now + delay;
}
