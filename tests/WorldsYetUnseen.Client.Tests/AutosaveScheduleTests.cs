namespace WorldsYetUnseen.Client.Tests;

internal static class AutosaveScheduleTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(30);

    internal static void WaitsForIntervalAndQuietMoment()
    {
        var schedule = new AutosaveSchedule(Start);
        Expect(schedule, Minutes(5) - TimeSpan.FromTicks(1), standing: false, walking: false);
        Expect(schedule, Minutes(5), standing: true, walking: false);
        Expect(schedule, Minutes(6) - TimeSpan.FromTicks(1), standing: true, walking: false);
        // A player who never stands still must not lose more than one extra minute.
        Expect(schedule, Minutes(6), standing: true, walking: true);
    }

    internal static void SavesAndRetriesRestartTheWait()
    {
        var schedule = new AutosaveSchedule(Start);
        schedule.Saved(Minutes(3));
        Expect(schedule, Minutes(7), standing: false, walking: false);
        Expect(schedule, Minutes(8), standing: true, walking: false);
        schedule.Postpone(Minutes(8), AutosaveSchedule.BusyDelay);
        Expect(schedule, Minutes(8), standing: false, walking: false);
        Expect(schedule, Minutes(8) + AutosaveSchedule.BusyDelay, standing: true, walking: false);
        schedule.Postpone(Minutes(9), AutosaveSchedule.RetryDelay);
        Expect(schedule, Minutes(9), standing: false, walking: false);
        Expect(schedule, Minutes(10), standing: true, walking: true);
        schedule.Saved(Minutes(10));
        Expect(schedule, Minutes(14), standing: false, walking: false);
        Expect(schedule, Minutes(15), standing: true, walking: false);
    }

    private static TimeSpan Minutes(double minutes) => Start + TimeSpan.FromMinutes(minutes);

    private static void Expect(AutosaveSchedule schedule, TimeSpan now, bool standing, bool walking)
    {
        if (schedule.IsDue(now, quiet: true) != standing || schedule.IsDue(now, quiet: false) != walking)
            throw new InvalidOperationException($"Unexpected autosave decision at {now}.");
    }
}
