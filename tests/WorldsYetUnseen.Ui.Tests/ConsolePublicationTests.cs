namespace WorldsYetUnseen.Client.Ui.Tests;

internal static class ConsolePublicationTests
{
    internal static void Run()
    {
        InitialFailureRetriesUnchangedView();
        DrawFailureDoesNotPublish();
        LatestViewAndReturnAfterFailure();
        HideAndReopenResetCache();
        Console.WriteLine("PASS: console publication failure, retry, latest-view, hide/reopen and error-capture checks (no native calls).");
    }

    private static void InitialFailureRetriesUnchangedView()
    {
        var fixture = new Fixture { NativeResult = 0 };
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1", "error", "report:5"]), "Failure must capture error immediately and stay hidden.");
        Require(!fixture.Publication.IsVisible, "Initial failed publication must stay hidden.");
        fixture.Events.Clear();
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1", "error"]), "Unchanged failed view must retry once without repeating its diagnostic.");
        fixture.Events.Clear();
        fixture.NativeResult = 1;
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1", "show"]), "Success must show without reading stale last error.");
        fixture.Events.Clear();
        fixture.Publication.Update(1);
        Require(fixture.Events.Count == 0, "Only complete success may cache the unchanged view.");
        fixture.NativeResult = 0;
        fixture.Publication.Update(2);
        Require(fixture.Events.SequenceEqual(["draw:2", "text:2", "error", "report:5"]), "A later failure streak must report once again.");
    }

    private static void DrawFailureDoesNotPublish()
    {
        var fixture = new Fixture { DrawResult = false };
        fixture.Publication.Update(1);
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "draw:1"]), "Failed drawing must retry without text, error or show callbacks.");
        fixture.DrawResult = true;
        fixture.Events.Clear();
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1", "show"]), "Draw failure must not cache success.");
        fixture.DrawResult = false;
        fixture.Publication.Update(2);
        fixture.DrawResult = true;
        fixture.Events.Clear();
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1"]), "A possibly partial failed draw must invalidate the previous value too.");
    }

    private static void LatestViewAndReturnAfterFailure()
    {
        var fixture = new Fixture();
        fixture.Publication.Update(1);
        fixture.NativeResult = 0;
        fixture.Publication.Update(2);
        Require(fixture.Publication.IsVisible, "A failed update must retain visibility so Hide can still close the panel.");
        fixture.NativeResult = 1;
        fixture.Events.Clear();
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1"]), "Returning to an old successful value after failure must repair its pixels and title.");
        fixture.NativeResult = 0;
        fixture.Publication.Update(2);
        fixture.NativeResult = 1;
        fixture.Events.Clear();
        fixture.Publication.Update(3);
        Require(fixture.Events.SequenceEqual(["draw:3", "text:3"]), "Recovery must publish the latest value, not a queued failed view.");
    }

    private static void HideAndReopenResetCache()
    {
        var fixture = new Fixture();
        fixture.Publication.Update(1);
        fixture.NativeResult = 0;
        fixture.Publication.Update(2);
        fixture.Publication.Reset();
        Require(!fixture.Publication.IsVisible, "Hide must clear visibility even after a failed update.");
        fixture.NativeResult = 1;
        fixture.Events.Clear();
        fixture.Publication.Update(1);
        Require(fixture.Events.SequenceEqual(["draw:1", "text:1", "show"]), "Reopen must paint and publish even an unchanged earlier value.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Fixture
    {
        internal List<string> Events { get; } = [];
        internal bool DrawResult { get; set; } = true;
        internal int NativeResult { get; set; } = 1;
        internal ConsolePublication<int> Publication { get; }

        internal Fixture()
        {
            Publication = new(
                value => { Events.Add($"draw:{value}"); return DrawResult; },
                value => { Events.Add($"text:{value}"); return NativeResult; },
                () => { Events.Add("error"); return 5; },
                () => Events.Add("show"),
                error => Events.Add($"report:{error}"));
        }
    }
}
