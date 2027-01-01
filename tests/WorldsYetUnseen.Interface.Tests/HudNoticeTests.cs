using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>Rank, repeats and end of the notices, and the direction of a value.</summary>
internal static class HudNoticeTests
{
    private const int Life = HudNotices.LifetimeMilliseconds;

    internal static void ErrorsOutrankWarningsAndHints()
    {
        var notices = new HudNotices();
        notices.Raise("Save failed.", HudTopic.Save, HudSeverity.Error, 0);
        notices.Raise("Aim closer.", HudTopic.Terrain, HudSeverity.Warning, 1);
        notices.Raise("Cable connected.", HudTopic.Build, HudSeverity.Hint, 2);
        notices.Raise("Power shortage.", HudTopic.Power, HudSeverity.Warning, 3);
        Expect(notices, 3, "Save failed.", "Power shortage.", "Aim closer.");
        Check(notices.Latest(3)?.Text == "Power shortage.", "The newest notice is not the latest.");
        notices.Raise("Ore +1", HudTopic.Terrain, HudSeverity.Hint, 4);
        Expect(notices, 4, "Save failed.", "Power shortage.", "Ore +1");
        // Three errors hide a newer hint. It comes back when one of them ends.
        notices.Raise("Autosave failed.", HudTopic.Autosave, HudSeverity.Error, 5);
        notices.Raise("The fall cost 3 health.", HudTopic.Life, HudSeverity.Error, 6);
        notices.Raise("Heater on.", HudTopic.Device, HudSeverity.Hint, 7);
        Expect(notices, 7, "The fall cost 3 health.", "Autosave failed.", "Save failed.");
        Check(notices.Latest(7)?.Text == "Heater on.", "An important notice replaced the newest one in the text.");
        Expect(notices, Life + 4, "The fall cost 3 health.", "Autosave failed.", "Heater on.");
    }

    internal static void ANoticeIsNeverQueuedTwice()
    {
        var notices = new HudNotices();
        notices.Raise("This world is read-only.", HudTopic.Build, HudSeverity.Warning, 0);
        notices.Raise("This world is read-only.", HudTopic.Build, HudSeverity.Warning, 1_000);
        Check(notices.Latest(1_000) is { Until: Life, Number: 1 }, "A repeated notice lasts longer.");
        notices.Raise("This world is read-only.", HudTopic.Device, HudSeverity.Warning, 1_100);
        Expect(notices, 1_100, "This world is read-only.");
        // Repeated after another one it is the newest again, with its whole time.
        notices.Raise("Cable canceled.", HudTopic.General, HudSeverity.Hint, 2_000);
        notices.Raise("This world is read-only.", HudTopic.Device, HudSeverity.Warning, 3_000);
        Expect(notices, 3_000, "This world is read-only.", "Cable canceled.");
        Check(notices.Latest(3_000)?.Until == 3_000 + Life, "The notice that came back ends early.");
        for (var revision = 0; revision < 50; revision++)
            notices.Raise($"Terrain changed (revision {revision})", HudTopic.Terrain, HudSeverity.Hint, 3_001);
        Expect(notices, 3_001, "This world is read-only.", "Terrain changed (revision 49)", "Cable canceled.");
    }

    internal static void NoticesEndOnTime()
    {
        var notices = new HudNotices();
        notices.Raise("First.", HudTopic.Save, HudSeverity.Hint, 100);
        notices.Raise("Second.", HudTopic.Scan, HudSeverity.Hint, 200);
        Expect(notices, 100 + Life - 1, "Second.", "First.");
        Expect(notices, 100 + Life, "Second.");
        Check(notices.Latest(200 + Life - 1)?.Text == "Second." && notices.Latest(200 + Life) is null, "The latest notice ends at the wrong time.");
        Expect(notices, 200 + Life);
        notices.Raise("Second.", HudTopic.Scan, HudSeverity.Hint, 200 + Life);
        Expect(notices, 200 + Life, "Second.");
        notices.Clear();
        Expect(notices, 200 + Life);
        Check(notices.Latest(200 + Life) is null, "A cleared notice is still there.");
    }

    internal static void WarningsNameTheNextStep()
    {
        Split("Mining held. Wait for confirmed terrain coverage.", "Mining held.", "Wait for confirmed terrain coverage.");
        Split("Autosave failed. Your earlier saves were kept.\nPress F5 to save.", "Autosave failed. Your earlier saves were kept.", "Press F5 to save.");
        Split("Aim at visible terrain 4.5–10 m away.", "Aim at visible terrain 4.5–10 m away.", null);
        Split("Construction commit held. Nothing changed.", "Construction commit held. Nothing changed.", null, HudNotices.NoStep);
        Split("Mining blocked.\nA small hole may still work. H switches.", "Mining blocked.", "A small hole may still work. H switches.",
            "A small hole may still work. H switches.");
        var notices = new HudNotices();
        notices.Raise("Saved. All is well.", HudTopic.Save, HudSeverity.Hint, 0);
        Check(notices.Latest(0) is { Reason: "Saved. All is well.", Step: null }, "A hint asks for something.");
        // A wrong step must not stop the game.
        Split("Held. Wait.", "Held. Wait.", null, "Go.");

        static void Split(string text, string reason, string? step, string? given = null)
        {
            var notices = new HudNotices();
            notices.Raise(text, HudTopic.General, HudSeverity.Warning, 0, given);
            Check(notices.Latest(0) is { } notice && notice.Text == text && notice.Reason == reason && notice.Step == step, $"Wrong step: {notices.Latest(0)}");
        }
    }

    internal static void TrendsShowTheDirection()
    {
        var meter = new HudTrendMeter();
        Check(meter.Observe(500, 0) == HudTrend.Steady && meter.Observe(450, 1_000) == HudTrend.Falling &&
            meter.Observe(450, 1_000 + HudTrendMeter.PauseMilliseconds - 1) == HudTrend.Falling &&
            meter.Observe(450, 1_000 + HudTrendMeter.PauseMilliseconds) == HudTrend.Steady &&
            meter.Observe(475, 4_000) == HudTrend.Rising && meter.Observe(470, 4_001) == HudTrend.Falling, "A trend is wrong.");
    }

    private static void Expect(HudNotices notices, long now, params string[] texts)
    {
        var shown = notices.Read(now).Select(static notice => notice.Text).ToArray();
        Check(shown.SequenceEqual(texts), $"Shown: {string.Join(" / ", shown)}");
    }
}
