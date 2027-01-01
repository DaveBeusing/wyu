namespace WorldsYetUnseen.Interface.Tests;

internal static class Program
{
    private static int Main()
    {
        (string Name, Action Run)[] tests =
        [
            (nameof(PageTests.ScaleFollowsDisplayWindowAndPlayer), PageTests.ScaleFollowsDisplayWindowAndPlayer),
            (nameof(PageTests.CompactLayoutAppliesBelowItsLimit), PageTests.CompactLayoutAppliesBelowItsLimit),
            (nameof(PageTests.InvalidWindowsAreRefused), PageTests.InvalidWindowsAreRefused),
            (nameof(PaletteTests.EveryTextIsReadableOverWhiteAndBlack), PaletteTests.EveryTextIsReadableOverWhiteAndBlack),
            (nameof(ViewTests.EveryViewFitsEveryWindow), ViewTests.EveryViewFitsEveryWindow),
            (nameof(ViewTests.UnchangedViewsDoNoWork), ViewTests.UnchangedViewsDoNoWork),
            (nameof(ViewTests.AFailedDrawingIsRepeated), ViewTests.AFailedDrawingIsRepeated),
            (nameof(ViewTests.ClipsInsideEachOtherKeepTheirCommonPart), ViewTests.ClipsInsideEachOtherKeepTheirCommonPart),
            (nameof(ViewTests.TextBelowTheSmallestSizeIsRefused), ViewTests.TextBelowTheSmallestSizeIsRefused),
            (nameof(ViewTests.EveryIconHasAPathInsideItsField), ViewTests.EveryIconHasAPathInsideItsField),
            (nameof(HudNoticeTests.ErrorsOutrankWarningsAndHints), HudNoticeTests.ErrorsOutrankWarningsAndHints),
            (nameof(HudNoticeTests.ANoticeIsNeverQueuedTwice), HudNoticeTests.ANoticeIsNeverQueuedTwice),
            (nameof(HudNoticeTests.NoticesEndOnTime), HudNoticeTests.NoticesEndOnTime),
            (nameof(HudNoticeTests.WarningsNameTheNextStep), HudNoticeTests.WarningsNameTheNextStep),
            (nameof(HudNoticeTests.TrendsShowTheDirection), HudNoticeTests.TrendsShowTheDirection),
            (nameof(HudViewTests.NothingCoversAnything), HudViewTests.NothingCoversAnything),
            (nameof(HudViewTests.AHealthyPlayerSeesOnlyTheReticle), HudViewTests.AHealthyPlayerSeesOnlyTheReticle),
            (nameof(HudViewTests.LostHealthIsAlwaysExplained), HudViewTests.LostHealthIsAlwaysExplained),
            (nameof(HudViewTests.ChangesStayFourSeconds), HudViewTests.ChangesStayFourSeconds),
            (nameof(HudViewTests.PartsFadeAndReducedMotionSwitches), HudViewTests.PartsFadeAndReducedMotionSwitches),
            (nameof(HudViewTests.RefusalsTakeThePlaceOfTheTarget), HudViewTests.RefusalsTakeThePlaceOfTheTarget),
            (nameof(HudViewTests.AStillHudAllocatesNothing), HudViewTests.AStillHudAllocatesNothing),
            (nameof(HudViewTests.TheMirrorKeepsTheSidebar), HudViewTests.TheMirrorKeepsTheSidebar),
            (nameof(HudViewTests.ErrorsAreNeverCrowdedOut), HudViewTests.ErrorsAreNeverCrowdedOut),
            (nameof(HudViewTests.ARefusalStaysAtItsTarget), HudViewTests.ARefusalStaysAtItsTarget),
            (nameof(HudViewTests.ATouchedWallChangesNothing), HudViewTests.ATouchedWallChangesNothing),
            (nameof(HudViewTests.ASessionStartsQuiet), HudViewTests.ASessionStartsQuiet),
        ];
        var failed = 0;
        foreach (var (name, run) in tests)
        {
            try { run(); Console.WriteLine($"PASS: {name}"); }
            catch (Exception error) { failed++; Console.Error.WriteLine($"FAIL: {name}: {error}"); }
        }
        Console.WriteLine($"WYU interface: {tests.Length - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    internal static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    internal static void Refused<TError>(Action action, string message) where TError : Exception
    {
        try { action(); }
        catch (TError) { return; }
        throw new InvalidOperationException(message);
    }
}
