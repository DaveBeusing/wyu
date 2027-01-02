namespace WorldsYetUnseen.Interface.Tests;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--previews", var directory])
            return Previews.Write(directory);
        if (args is ["--recipe", var recipe])
        {
            File.WriteAllText(recipe, Previews.Recipe());
            return 0;
        }
        if (args is ["--measure"])
        {
            ComposerTests.Measure();
            return 0;
        }
        if (args is ["--measure-start", ("cold" or "warm") and var start])
        {
            ComposerTests.MeasureStart(warm: start == "warm");
            return 0;
        }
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
            (nameof(ComposerTests.InstrumentsStayUntilTheNextScreen), ComposerTests.InstrumentsStayUntilTheNextScreen),
            (nameof(ComposerTests.DiagnosticsStayBehindTheWordsOfTheGame), ComposerTests.DiagnosticsStayBehindTheWordsOfTheGame),
            (nameof(ComposerTests.KeptPartsLookLikeNewOnes), ComposerTests.KeptPartsLookLikeNewOnes),
            (nameof(ComposerTests.EveryKindOfScreenIsPrepared), ComposerTests.EveryKindOfScreenIsPrepared),
            (nameof(CompassTests.DirectionsAreRightInAllQuadrants), CompassTests.DirectionsAreRightInAllQuadrants),
            (nameof(CompassTests.LettersFadeAtBothPoles), CompassTests.LettersFadeAtBothPoles),
            (nameof(CompassTests.TargetsWithoutADirectionStayVisible), CompassTests.TargetsWithoutADirectionStayVisible),
            (nameof(CompassTests.MarkersStackAndWaitAtTheEdges), CompassTests.MarkersStackAndWaitAtTheEdges),
            (nameof(CompassTests.TargetsBehindKeepTheirEdge), CompassTests.TargetsBehindKeepTheirEdge),
            (nameof(CompassTests.TheStripFollowsTheView), CompassTests.TheStripFollowsTheView),
            (nameof(CompassTests.TurningBuildsNoText), CompassTests.TurningBuildsNoText),
            (nameof(CompassTests.TheTextNamesEveryTarget), CompassTests.TheTextNamesEveryTarget),
            (nameof(CompassTests.TheStripHidesWithoutATarget), CompassTests.TheStripHidesWithoutATarget),
            (nameof(HudNoticeTests.ErrorsOutrankWarningsAndHints), HudNoticeTests.ErrorsOutrankWarningsAndHints),
            (nameof(HudNoticeTests.ANoticeIsNeverQueuedTwice), HudNoticeTests.ANoticeIsNeverQueuedTwice),
            (nameof(HudNoticeTests.NoticesEndOnTime), HudNoticeTests.NoticesEndOnTime),
            (nameof(HudNoticeTests.WarningsNameTheNextStep), HudNoticeTests.WarningsNameTheNextStep),
            (nameof(HudNoticeTests.TrendsShowTheDirection), HudNoticeTests.TrendsShowTheDirection),
            (nameof(InstrumentTests.OnlyOneInstrumentIsShown), InstrumentTests.OnlyOneInstrumentIsShown),
            (nameof(InstrumentTests.EveryTextHasItsOwnPlace), InstrumentTests.EveryTextHasItsOwnPlace),
            (nameof(InstrumentTests.DigitsDoNotFlicker), InstrumentTests.DigitsDoNotFlicker),
            (nameof(InstrumentTests.TheTextKeepsItsWords), InstrumentTests.TheTextKeepsItsWords),
            (nameof(ConsoleTests.EveryRowCanBeReached), ConsoleTests.EveryRowCanBeReached),
            (nameof(ConsoleTests.LongLinesContinueInTheNextRow), ConsoleTests.LongLinesContinueInTheNextRow),
            (nameof(ConsoleTests.TheCursorAndTheSelectionStayVisible), ConsoleTests.TheCursorAndTheSelectionStayVisible),
            (nameof(ConsoleTests.SuggestionsAreWholeWords), ConsoleTests.SuggestionsAreWholeWords),
            (nameof(ConsoleTests.TheTextKeepsTheFormOfThePresentPanel), ConsoleTests.TheTextKeepsTheFormOfThePresentPanel),
            (nameof(ConsoleTests.TextFieldsEditWholeCharacters), ConsoleTests.TextFieldsEditWholeCharacters),
            (nameof(PerformanceTests.TheLongestTextIsComplete), PerformanceTests.TheLongestTextIsComplete),
            (nameof(PerformanceTests.TheCostIsReadableAndHonest), PerformanceTests.TheCostIsReadableAndHonest),
            (nameof(Previews.TheAtlasHasTheIconsOfTheCode), Previews.TheAtlasHasTheIconsOfTheCode),
            (nameof(Previews.TextKeepsItsLinesAtEveryScale), Previews.TextKeepsItsLinesAtEveryScale),
            (nameof(Previews.SimulatedSightKeepsGrayAndReadableText), Previews.SimulatedSightKeepsGrayAndReadableText),
            (nameof(StateSignTests.MenusNeedNoColor), StateSignTests.MenusNeedNoColor),
            (nameof(StateSignTests.TheDisplayNeedsNoColor), StateSignTests.TheDisplayNeedsNoColor),
            (nameof(Previews.PicturesAreFixedAndUseEveryGlyph), Previews.PicturesAreFixedAndUseEveryGlyph),
            (nameof(ComposerTests.OnlyVisiblePartsAreDrawn), ComposerTests.OnlyVisiblePartsAreDrawn),
            (nameof(ComposerTests.LongTextFitsBelowTheCompass), ComposerTests.LongTextFitsBelowTheCompass),
            (nameof(MenuTests.KeyboardAloneReachesAndUsesEverything), MenuTests.KeyboardAloneReachesAndUsesEverything),
            (nameof(MenuTests.MouseAloneReachesAndUsesEverything), MenuTests.MouseAloneReachesAndUsesEverything),
            (nameof(MenuTests.EveryPageWorksWithOneDeviceAlone), MenuTests.EveryPageWorksWithOneDeviceAlone),
            (nameof(MenuTests.EnterConfirmsOnlyWhatWasDrawn), MenuTests.EnterConfirmsOnlyWhatWasDrawn),
            (nameof(MenuTests.LostInputTriggersNothing), MenuTests.LostInputTriggersNothing),
            (nameof(MenuTests.FocusSurvivesEveryChangeOfThePage), MenuTests.FocusSurvivesEveryChangeOfThePage),
            (nameof(MenuTests.FocusReturnsAfterAPageCloses), MenuTests.FocusReturnsAfterAPageCloses),
            (nameof(MenuTests.TheSelectedRowIsAlwaysInView), MenuTests.TheSelectedRowIsAlwaysInView),
            (nameof(MenuTests.HoverLeavesTheFocusAlone), MenuTests.HoverLeavesTheFocusAlone),
            (nameof(MenuTests.QuestionsStartOnTheSafeAnswer), MenuTests.QuestionsStartOnTheSafeAnswer),
            (nameof(MenuTests.EscapeGoesOneStepBack), MenuTests.EscapeGoesOneStepBack),
            (nameof(MenuTests.TextFieldsEditWholeCharacters), MenuTests.TextFieldsEditWholeCharacters),
            (nameof(MenuTests.KeyFieldsPassEveryKeyToTheHost), MenuTests.KeyFieldsPassEveryKeyToTheHost),
            (nameof(MenuTests.ShortcutsWorkWithTheirRules), MenuTests.ShortcutsWorkWithTheirRules),
            (nameof(MenuTests.AButtonUnderAChangedPageIsNotReleased), MenuTests.AButtonUnderAChangedPageIsNotReleased),
            (nameof(MenuTests.TabsKeepTheFocusWhileTheyChangeThePage), MenuTests.TabsKeepTheFocusWhileTheyChangeThePage),
            (nameof(MenuTests.AnUnchangedPageGivesTheSameState), MenuTests.AnUnchangedPageGivesTheSameState),
            (nameof(MenuTests.FastSteppingCountsEveryPress), MenuTests.FastSteppingCountsEveryPress),
            (nameof(MenuTests.AKeyEndsAHeldMouseButton), MenuTests.AKeyEndsAHeldMouseButton),
            (nameof(MenuTests.AShortcutIsNotTypedIntoItsField), MenuTests.AShortcutIsNotTypedIntoItsField),
            (nameof(MenuTests.AnotherTextTakesThePlaceOfAMarkedOne), MenuTests.AnotherTextTakesThePlaceOfAMarkedOne),
            (nameof(MenuTests.AQuestionEndsOrStartsAgainWhenItChanges), MenuTests.AQuestionEndsOrStartsAgainWhenItChanges),
            (nameof(MenuTests.TwoListsShareOneFocus), MenuTests.TwoListsShareOneFocus),
            (nameof(MenuTests.InvalidPagesAreRefused), MenuTests.InvalidPagesAreRefused),
            (nameof(StartTests.ContinueComesFirstWhenThereIsASave), StartTests.ContinueComesFirstWhenThereIsASave),
            (nameof(StartTests.ActionsBelongToTheSelectedWorld), StartTests.ActionsBelongToTheSelectedWorld),
            (nameof(StartTests.WithoutAWorldTheActionsSayWhy), StartTests.WithoutAWorldTheActionsSayWhy),
            (nameof(StartTests.EveryWorldSaysWhatIsWrong), StartTests.EveryWorldSaysWhatIsWrong),
            (nameof(StartTests.NewWorldsRefuseWrongSeedsAndNames), StartTests.NewWorldsRefuseWrongSeedsAndNames),
            (nameof(StartTests.RenamingStartsInTheField), StartTests.RenamingStartsInTheField),
            (nameof(StartTests.LoadingInventsNoProgress), StartTests.LoadingInventsNoProgress),
            (nameof(StartTests.NoExplanationIsCutOff), StartTests.NoExplanationIsCutOff),
            (nameof(SettingsTests.EverySettingCanBeChangedByItsRow), SettingsTests.EverySettingCanBeChangedByItsRow),
            (nameof(SettingsTests.ApplyNeedsAChangeWithoutAConflict), SettingsTests.ApplyNeedsAChangeWithoutAConflict),
            (nameof(SettingsTests.TheSizeChangesWhileThePageIsOpen), SettingsTests.TheSizeChangesWhileThePageIsOpen),
            (nameof(SettingsTests.TheOpacityReachesThePanels), SettingsTests.TheOpacityReachesThePanels),
            (nameof(SettingsTests.LeavingNamesWhatIsLostAndStartsSafe), SettingsTests.LeavingNamesWhatIsLostAndStartsSafe),
            (nameof(SettingsTests.ARunningSaveLocksThePause), SettingsTests.ARunningSaveLocksThePause),
            (nameof(StartTests.AClickSelectsAWorldBeforeAnotherOpensIt), StartTests.AClickSelectsAWorldBeforeAnotherOpensIt),
            (nameof(HudViewTests.NothingCoversAnything), HudViewTests.NothingCoversAnything),
            (nameof(HudViewTests.AHealthyPlayerSeesOnlyTheReticle), HudViewTests.AHealthyPlayerSeesOnlyTheReticle),
            (nameof(HudViewTests.LostHealthIsAlwaysExplained), HudViewTests.LostHealthIsAlwaysExplained),
            (nameof(HudViewTests.ChangesStayFourSeconds), HudViewTests.ChangesStayFourSeconds),
            (nameof(HudViewTests.PartsFadeAndReducedMotionSwitches), HudViewTests.PartsFadeAndReducedMotionSwitches),
            (nameof(HudViewTests.RefusalsTakeThePlaceOfTheTarget), HudViewTests.RefusalsTakeThePlaceOfTheTarget),
            (nameof(HudViewTests.AStillHudAllocatesNothing), HudViewTests.AStillHudAllocatesNothing),
            (nameof(HudViewTests.TheMirrorKeepsTheSidebar), HudViewTests.TheMirrorKeepsTheSidebar),
            (nameof(HudViewTests.ErrorsAreNeverCrowdedOut), HudViewTests.ErrorsAreNeverCrowdedOut),
            (nameof(HudViewTests.AdviceAboutAPlaceIsWholeOrWaits), HudViewTests.AdviceAboutAPlaceIsWholeOrWaits),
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
