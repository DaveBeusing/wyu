using System.Text;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client.Tests;

internal static class Program
{
    private const string Valid = "{\"version\":1,\"sizeIndex\":2,\"sensitivity\":175,\"invertVertical\":true}";
    private static readonly AlphaSettings Expected = new(2, 175, true);
    private static readonly string[] AudioFields = ["masterVolume", "effectsVolume", "environmentVolume"];
    private static readonly string[] InvalidAudioVolumes = ["-0.1", "1.1", "1e100", "null", "true", "\"0.5\""];
    private static readonly string[] InvalidPictureFields = ["\"nightSky\":\"Moon\"", "\"nightSky\":\"1\"", "\"nightSky\":1", "\"clouds\":\"low\"", "\"clouds\":\"Low, High\"", "\"clouds\":null", "\"groundFog\":\"true\"", "\"distantHills\":0", "\"rain\":\"On\"", "\"propShadows\":1",
        "\"brightness\":49", "\"brightness\":201", "\"brightness\":100.5", "\"brightness\":\"100\"", "\"brightness\":null", "\"autosave\":1", "\"autosave\":\"false\"", "\"autosave\":null"];
    private static readonly string[] InvalidLookFields = ["\"interfaceSize\":99", "\"interfaceSize\":201", "\"interfaceSize\":\"150\"", "\"hudMode\":\"always\"", "\"hudMode\":1", "\"highContrast\":1", "\"panelOpacity\":85", "\"panelOpacity\":101", "\"reducedMotion\":null"];
    private static readonly string[] InvalidAudioMutes = ["null", "0", "\"true\""];

    private static int Main()
    {
        (string Name, Action Run)[] tests =
        [
            (nameof(MeshUploadObservationTests.ScalarRoundtripIsLosslessAndCultureIndependent), MeshUploadObservationTests.ScalarRoundtripIsLosslessAndCultureIndependent),
            (nameof(MeshUploadObservationTests.StrictSchemaRejectsMissingDuplicateUnknownAndNumericCoercion), MeshUploadObservationTests.StrictSchemaRejectsMissingDuplicateUnknownAndNumericCoercion),
            (nameof(MeshUploadObservationTests.UnknownIsNotZeroAndOverflowIsNotUsable), MeshUploadObservationTests.UnknownIsNotZeroAndOverflowIsNotUsable),
            (nameof(MeshUploadObservationTests.OwnersRemainSeparateAndReaderIsBounded), MeshUploadObservationTests.OwnersRemainSeparateAndReaderIsBounded),
            (nameof(AudioEvidenceTests.DisabledAndInvalidPathsDoNotCreateOutput), AudioEvidenceTests.DisabledAndInvalidPathsDoNotCreateOutput),
            (nameof(AudioEvidenceTests.StoppedEvidenceSeparatesIntentTimingAndAdmissions), AudioEvidenceTests.StoppedEvidenceSeparatesIntentTimingAndAdmissions),
            (nameof(AudioEvidenceTests.FixedBoundsAndEmptySamplesRemainExplicit), AudioEvidenceTests.FixedBoundsAndEmptySamplesRemainExplicit),
            (nameof(AudioEvidenceTests.UnstoppedOutputAndExistingReportCannotBecomeSuccess), AudioEvidenceTests.UnstoppedOutputAndExistingReportCannotBecomeSuccess),
            (nameof(TerrainImageHoldTests.WalkingAndDiggingKeepTheImage), TerrainImageHoldTests.WalkingAndDiggingKeepTheImage),
            (nameof(TerrainImageHoldTests.OtherPlacesNeedTheMask), TerrainImageHoldTests.OtherPlacesNeedTheMask),
            (nameof(TextMirrorTests.ScriptsReadTheWordsOfWindowsWithoutASize), TextMirrorTests.ScriptsReadTheWordsOfWindowsWithoutASize),
            (nameof(DisplayScaleTests.WindowSizesKeepTheirShapeAtCommonScales), DisplayScaleTests.WindowSizesKeepTheirShapeAtCommonScales),
            (nameof(DisplayScaleTests.UnitsNeverExceedTheWindow), DisplayScaleTests.UnitsNeverExceedTheWindow),
            (nameof(DisplayScaleTests.MouseTurnsTheViewEquallyFar), DisplayScaleTests.MouseTurnsTheViewEquallyFar),
            (nameof(DisplayScaleTests.MissingScaleMeansStandardPixels), DisplayScaleTests.MissingScaleMeansStandardPixels),
            (nameof(CancellationSourceStatesRemainDistinct), CancellationSourceStatesRemainDistinct),
            (nameof(CancellationDiagnosticIsCultureIndependent), CancellationDiagnosticIsCultureIndependent),
            (nameof(AudioConsoleGuardTests.MeasuredStatesKeepDiskAndLiveSettings), AudioConsoleGuardTests.MeasuredStatesKeepDiskAndLiveSettings),
            (nameof(AudioSettingsLegacyRoundTripAndValidation), AudioSettingsLegacyRoundTripAndValidation),
            (nameof(AudioSettingsInvalidOriginalIsPreserved), AudioSettingsInvalidOriginalIsPreserved),
            (nameof(SkyEffectsRoundTripAndValidation), SkyEffectsRoundTripAndValidation),
            (nameof(MenuKeysTests.ChangedKeysShowInEveryHint), MenuKeysTests.ChangedKeysShowInEveryHint),
            (nameof(MenuKeysTests.KeysPageShowsEveryActionAndConflict), MenuKeysTests.KeysPageShowsEveryActionAndConflict),
            (nameof(MenuKeysTests.KeyFieldsKeepTheRulesOfTheKeys), MenuKeysTests.KeyFieldsKeepTheRulesOfTheKeys),
            (nameof(PauseScreensTests.ApplyCancelAndUndo), PauseScreensTests.ApplyCancelAndUndo),
            (nameof(PauseScreensTests.AFailedSaveKeepsThePageAndTheSettings), PauseScreensTests.AFailedSaveKeepsThePageAndTheSettings),
            (nameof(PauseScreensTests.TheWindowKeepsItsSizeForTheWayBack), PauseScreensTests.TheWindowKeepsItsSizeForTheWayBack),
            (nameof(PauseScreensTests.TheLookChangesAtOnceAndComesBack), PauseScreensTests.TheLookChangesAtOnceAndComesBack),
            (nameof(PauseScreensTests.KeysFollowTheSameDraft), PauseScreensTests.KeysFollowTheSameDraft),
            (nameof(PauseScreensTests.LeavingAsksOnlyWhenSomethingIsLost), PauseScreensTests.LeavingAsksOnlyWhenSomethingIsLost),
            (nameof(PauseScreensTests.PlayTimesAreWords), PauseScreensTests.PlayTimesAreWords),
            (nameof(StartScreensTests.ContinueGoesOnWithTheLastGame), StartScreensTests.ContinueGoesOnWithTheLastGame),
            (nameof(StartScreensTests.WorldsAreNamedCopiedAndDeleted), StartScreensTests.WorldsAreNamedCopiedAndDeleted),
            (nameof(StartScreensTests.NothingHappensWhileFilesAreWritten), StartScreensTests.NothingHappensWhileFilesAreWritten),
            (nameof(StartScreensTests.AWorldWithTwoSavesAsksWhichOne), StartScreensTests.AWorldWithTwoSavesAsksWhichOne),
            (nameof(StartScreensTests.OldAndRefusedWorlds), StartScreensTests.OldAndRefusedWorlds),
            (nameof(StartScreensTests.NewWorldsTakeKindNameAndSeed), StartScreensTests.NewWorldsTakeKindNameAndSeed),
            (nameof(StartScreensTests.MissionsExplainThemselvesOnce), StartScreensTests.MissionsExplainThemselvesOnce),
            (nameof(StartScreensTests.LongListsGoOn), StartScreensTests.LongListsGoOn),
            (nameof(StartScreensTests.TheWorldsAloneAndTheSettings), StartScreensTests.TheWorldsAloneAndTheSettings),
            (nameof(InterfaceSettingsRoundTripAndValidation), InterfaceSettingsRoundTripAndValidation),
            (nameof(KeyBindingsTests.ChangedKeysSurviveARestart), KeyBindingsTests.ChangedKeysSurviveARestart),
            (nameof(KeyBindingsTests.StandardKeysHaveNoConflictsAndStay), KeyBindingsTests.StandardKeysHaveNoConflictsAndStay),
            (nameof(KeyBindingsTests.OldAndDamagedKeysAreHandled), KeyBindingsTests.OldAndDamagedKeysAreHandled),
            (nameof(KeyBindingsTests.ConflictsDependOnThePlace), KeyBindingsTests.ConflictsDependOnThePlace),
            (nameof(KeyBindingsTests.NewActionsNeverTakeAChosenKey), KeyBindingsTests.NewActionsNeverTakeAChosenKey),
            (nameof(KeyBindingsTests.ReservedKeysAreRefused), KeyBindingsTests.ReservedKeysAreRefused),
            (nameof(FullScreenTests.EnteringAndLeavingKeepsTheWindow), FullScreenTests.EnteringAndLeavingKeepsTheWindow),
            (nameof(FullScreenTests.EveryRefusedStepRestoresTheWindow), FullScreenTests.EveryRefusedStepRestoresTheWindow),
            (nameof(FullScreenTests.RefusedLeavingStaysInFullScreen), FullScreenTests.RefusedLeavingStaysInFullScreen),
            (nameof(FullScreenTests.FullScreenFollowsItsMonitor), FullScreenTests.FullScreenFollowsItsMonitor),
            (nameof(FullScreenTests.ChoiceSurvivesARestart), FullScreenTests.ChoiceSurvivesARestart),
            (nameof(ExactByteBoundaryAndShortReads), ExactByteBoundaryAndShortReads),
            (nameof(GrowingAndHugeStreamsStayBounded), GrowingAndHugeStreamsStayBounded),
            (nameof(MalformedDepthAndVersionRecovery), MalformedDepthAndVersionRecovery),
            (nameof(ReadFailureUsesDefaults), ReadFailureUsesDefaults),
            (nameof(OneBadValueCostsOnlyItsSetting), OneBadValueCostsOnlyItsSetting),
            (nameof(LoadNeverMutatesRejectedBytes), LoadNeverMutatesRejectedBytes),
            (nameof(SaveRestartAndCompatibleCleanup), SaveRestartAndCompatibleCleanup),
            (nameof(SavePreservesActualRejectedOriginal), SavePreservesActualRejectedOriginal),
            (nameof(FailedReplacementPreservesOriginal), FailedReplacementPreservesOriginal),
            (nameof(PropRevealTests.WavesReachEveryCellOnTime), PropRevealTests.WavesReachEveryCellOnTime),
            (nameof(PropRevealTests.LongFrameShowsMissedWavesAtOnce), PropRevealTests.LongFrameShowsMissedWavesAtOnce),
            (nameof(PropRevealTests.SmallPlacementsKeepTheirOrder), PropRevealTests.SmallPlacementsKeepTheirOrder),
            (nameof(PlayCheckTests.GuardToleratesOnlyTheJiggler), PlayCheckTests.GuardToleratesOnlyTheJiggler),
            (nameof(PlayCheckTests.InterfaceTimesAreWrittenAndRead), PlayCheckTests.InterfaceTimesAreWrittenAndRead),
            (nameof(PlayCheckTests.PicturesAreMeasuredAndWritten), PlayCheckTests.PicturesAreMeasuredAndWritten),
            (nameof(PlayCheckTests.PanelTextsAreRead), PlayCheckTests.PanelTextsAreRead),
            (nameof(PlayCheckMenuTests.WorldsAreCreatedOpenedAndNamed), PlayCheckMenuTests.WorldsAreCreatedOpenedAndNamed),
            (nameof(PlayCheckMenuTests.SettingsAreChosenAndSaved), PlayCheckMenuTests.SettingsAreChosenAndSaved),
            (nameof(PlayCheckMenuTests.LeavingSavesOrNot), PlayCheckMenuTests.LeavingSavesOrNot),
            (nameof(PlayCheckTests.AimFindsAThingBesideTheFirstView), PlayCheckTests.AimFindsAThingBesideTheFirstView),
            (nameof(PlayCheckTests.CopiedWorldsKeepEmptyFolders), PlayCheckTests.CopiedWorldsKeepEmptyFolders),
            (nameof(FlightCheckTests.OutlinesAreFollowedButLightIsIgnored), FlightCheckTests.OutlinesAreFollowedButLightIsIgnored),
            (nameof(FlightCheckTests.FlightsAreJudged), FlightCheckTests.FlightsAreJudged),
            (nameof(AutosaveScheduleTests.WaitsForIntervalAndQuietMoment), AutosaveScheduleTests.WaitsForIntervalAndQuietMoment),
            (nameof(AutosaveScheduleTests.SavesAndRetriesRestartTheWait), AutosaveScheduleTests.SavesAndRetriesRestartTheWait),
            (nameof(SaveTimeTests.MissionUsesNewestCommittedSave), SaveTimeTests.MissionUsesNewestCommittedSave),
            (nameof(SaveTimeTests.VolumeUsesMemberOfGeneration), SaveTimeTests.VolumeUsesMemberOfGeneration),
            (nameof(SaveTimeTests.FormatIsLocalAndCultureIndependent), SaveTimeTests.FormatIsLocalAndCultureIndependent),
        ];
        int failed = 0;
        foreach (var (name, run) in tests)
        {
            try { run(); Console.WriteLine($"PASS: {name}"); }
            catch (Exception error) { failed++; Console.Error.WriteLine($"FAIL: {name}: {error}"); }
        }
        Console.WriteLine($"WYU client: {tests.Length - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void CancellationSourceStatesRemainDistinct()
    {
        for (var sources = 0; sources < 8; sources++)
        {
            using var guard = new CancellationTokenSource();
            using var console = new CancellationTokenSource();
            using var local = new CancellationTokenSource();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(guard.Token, console.Token, local.Token);
            if ((sources & 1) != 0) guard.Cancel();
            if ((sources & 2) != 0) console.Cancel();
            if ((sources & 4) != 0) local.Cancel();
            var message = ExplorationCancellation.Describe(180000, 180001, guard.Token, console.Token, linked.Token);
            var expected = $"guardRequested={((sources & 1) != 0)} consoleRequested={((sources & 2) != 0)} observedRequested={sources != 0}";
            if (!message.Contains(expected, StringComparison.Ordinal) ||
                !message.EndsWith("not first-cause attribution", StringComparison.Ordinal))
                throw new InvalidOperationException("Cancellation sources were conflated or a race was attributed to one cause.");
        }
    }

    private static void CancellationDiagnosticIsCultureIndependent()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            var message = ExplorationCancellation.Describe(180000, 180001.125, default, default, default);
            if (!message.Contains("allowanceMs=180000.000 elapsedMs=180001.125", StringComparison.Ordinal))
                throw new InvalidOperationException("Cancellation timing cannot be parsed consistently across cultures.");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    private static void AudioSettingsLegacyRoundTripAndValidation() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), Valid);
        Check(store.Load() == (Expected, null), "Legacy audio defaults changed");
        var levels = Expected with { MasterVolume = 0.35f, EffectsVolume = 0, EnvironmentVolume = 1, Muted = true };
        store.Publish(levels);
        Check(store.Load() == (levels, null), "Audio levels did not survive restart");
        foreach (float invalid in new[] { -0.01f, 1.01f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Check(!(levels with { MasterVolume = invalid }).IsValid, "Invalid master accepted");
            Check(!(levels with { EffectsVolume = invalid }).IsValid, "Invalid effects accepted");
            Check(!(levels with { EnvironmentVolume = invalid }).IsValid, "Invalid environment accepted");
            bool rejected = false;
            try { store.Publish(levels with { MasterVolume = invalid }); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected && store.Load().Value == levels, "Invalid save changed valid levels");
        }
        foreach (string field in AudioFields)
        foreach (string value in InvalidAudioVolumes)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + ",\"" + field + "\":" + value + "}"));
            KeepsTheOthers(AlphaSettingsStore.LoadFrom(input));
        }
        foreach (string value in InvalidAudioMutes)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + ",\"muted\":" + value + "}"));
            KeepsTheOthers(AlphaSettingsStore.LoadFrom(input));
        }
    });

    private static void AudioSettingsInvalidOriginalIsPreserved() => WithDirectory(directory =>
    {
        string path = Path.Combine(directory, "settings.json");
        byte[] original = Encoding.UTF8.GetBytes(Valid[..^1] + ",\"masterVolume\":-1}");
        File.WriteAllBytes(path, original);
        var store = new AlphaSettingsStore(directory);
        KeepsTheOthers(store.Load());
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "Invalid audio load changed bytes");
        store.Publish(Expected);
        Check(Directory.GetFiles(directory, "settings-rejected-*.json").Any(p => File.ReadAllBytes(p).AsSpan().SequenceEqual(original)),
            "Invalid audio original was not preserved on replacement");
    });

    private static void SkyEffectsRoundTripAndValidation() => WithDirectory(directory =>
    {
        // A file from before the effects existed keeps its values and starts with all effects off.
        using (var legacy = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + ",\"masterVolume\":0.5,\"muted\":true}")))
            Check(AlphaSettingsStore.LoadFrom(legacy) == (Expected with { MasterVolume = 0.5f, Muted = true }, null) &&
                !AlphaSettings.Defaults.Sky.Any && AlphaSettings.Defaults is { Brightness: 100, Autosave: true }, "Legacy settings changed or enabled effects");
        var store = new AlphaSettingsStore(directory);
        foreach (var night in Enum.GetValues<NightSkyEffect>())
        foreach (var clouds in Enum.GetValues<CloudEffect>())
        {
            var settings = Expected with { Sky = new(night, clouds, clouds == CloudEffect.Low, night == NightSkyEffect.Stars, night == NightSkyEffect.Off, clouds == CloudEffect.High), Brightness = 50 + 50 * (int)clouds, Autosave = clouds != CloudEffect.Low };
            store.Publish(settings);
            Check(store.Load() == (settings, null), $"Sky effects lost: {settings.Sky}");
        }
        foreach (string field in InvalidPictureFields)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + "," + field + "}"));
            KeepsTheOthers(AlphaSettingsStore.LoadFrom(input));
        }
        Check(!(Expected with { Sky = new((NightSkyEffect)9) }).IsValid && !(Expected with { Sky = new(Clouds: (CloudEffect)9) }).IsValid,
            "Unknown sky effects accepted");
    });

    private static void InterfaceSettingsRoundTripAndValidation() => WithDirectory(directory =>
    {
        using (var legacy = new MemoryStream(Encoding.UTF8.GetBytes(Valid)))
            Check(AlphaSettingsStore.LoadFrom(legacy).Value is { Interface: null, Look: { Size: 100, Opacity: Palette.MinimumOpacity } }, "A file of today keeps the standard look");
        var store = new AlphaSettingsStore(directory);
        foreach (var look in new InterfaceSettings?[] { null, new(200, HudMode.Essential, true, Palette.MaximumOpacity, true), new(125, HudMode.Always) })
        {
            store.Publish(Expected with { Interface = look });
            Check(store.Load() == (Expected with { Interface = look }, null), $"Look lost: {look}");
        }
        foreach (var field in InvalidLookFields)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + "," + field + "}"));
            KeepsTheOthers(AlphaSettingsStore.LoadFrom(input));
        }
        Check(!(Expected with { Interface = new(Size: 99) }).IsValid && !(Expected with { Interface = new(Hud: (HudMode)9) }).IsValid && !(Expected with { Interface = new(Opacity: 101) }).IsValid,
            "An impossible look is accepted");
    });

    private static void ExactByteBoundaryAndShortReads()
    {
        foreach (string prefix in new[] { Valid, "\uFEFF" + Valid })
        foreach (int length in new[] { Encoding.UTF8.GetByteCount(prefix), AlphaSettingsStore.MaximumFileBytes })
        {
            using var stream = new GeneratedStream(length, prefix, 7);
            var result = AlphaSettingsStore.LoadFrom(stream);
            Check(result.Value == Expected && result.Notice is null, $"Valid {length}-byte file rejected");
            Check(stream.BytesRead == length, "Short reads were mistaken for EOF");
        }
        using var tooLarge = new GeneratedStream(AlphaSettingsStore.MaximumFileBytes + 1L, Valid, 5);
        Rejected(AlphaSettingsStore.LoadFrom(tooLarge));
        Check(tooLarge.BytesRead == AlphaSettingsStore.MaximumFileBytes + 1, "Overflow sentinel missing");
    }

    private static void GrowingAndHugeStreamsStayBounded()
    {
        // Length is deliberately stale (zero) and the stream is non-seekable.
        using (var warm = new GeneratedStream(1L << 30, Valid, 4096))
            Rejected(AlphaSettingsStore.LoadFrom(warm));
        using var huge = new GeneratedStream(1L << 30, Valid, 13);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = AlphaSettingsStore.LoadFrom(huge);
        long allocation = GC.GetAllocatedBytesForCurrentThread() - before;
        Rejected(result);
        Check(huge.BytesRead == AlphaSettingsStore.MaximumFileBytes + 1, "Read continued into huge input");
        Check(allocation < 1024 * 1024, $"Oversized startup allocated {allocation} bytes");
        Console.WriteLine($"Bounded startup: {huge.BytesRead} bytes read, {allocation} managed bytes allocated.");
    }

    private static void MalformedDepthAndVersionRecovery()
    {
        string[] invalid = ["", "{", "[]", Valid.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal),
            "{\"value\":\"" + new string('x', 100_000) + "\"}",
            "{" + string.Join(',', Enumerable.Repeat("\"x\":0", 20_000)) + "}",
            "{\"x\":" + new string('[', 17) + "0" + new string(']', 17) + "}"];
        foreach (string value in invalid)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(value));
            Rejected(AlphaSettingsStore.LoadFrom(stream));
        }
        // Unknown fields remain compatible inside the explicit depth bound.
        string atDepth = Valid[..^1] + ",\"x\":" + new string('[', 15) + "0" + new string(']', 15) + "}";
        using var boundary = new MemoryStream(Encoding.UTF8.GetBytes(atDepth));
        Check(AlphaSettingsStore.LoadFrom(boundary).Value == Expected, "Depth boundary rejected");
    }

    private static void ReadFailureUsesDefaults()
    {
        using var fault = new GeneratedStream(1024, Valid, 7, throwAfter: 28);
        var result = AlphaSettingsStore.LoadFrom(fault);
        Rejected(result);
        Check(result.Notice!.Contains("unreadable", StringComparison.Ordinal), "Missing I/O recovery notice");
        WithDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, Valid);
            using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Rejected(new AlphaSettingsStore(directory).Load());
        });
    }

    private static void LoadNeverMutatesRejectedBytes() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        Check(store.Load() == (AlphaSettings.Defaults, null), "Missing file should quietly use defaults");
        string path = Path.Combine(directory, "settings.json");
        byte[] original = Encoding.UTF8.GetBytes("{invalid");
        File.WriteAllBytes(path, original);
        Rejected(store.Load());
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "Load changed rejected bytes");
        Check(Directory.GetFiles(directory).Length == 1, "Load created a backup");
    });

    private static void SaveRestartAndCompatibleCleanup() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        store.Publish(Expected);
        Check(new AlphaSettingsStore(directory).Load() == (Expected, null), "First save/restart failed");
        store.Publish(AlphaSettings.Defaults);
        Check(new AlphaSettingsStore(directory).Load() == (AlphaSettings.Defaults, null), "Replacement/restart failed");
        Check(Directory.GetFiles(directory).Length == 1, "Compatible backup or temp leaked");
    });

    private static void SavePreservesActualRejectedOriginal() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        string path = Path.Combine(directory, "settings.json");
        string[] rejected = ["{malformed", Valid.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal), new string('x', 2 * AlphaSettingsStore.MaximumFileBytes)];
        for (int i = 0; i < rejected.Length; i++)
        {
            File.WriteAllText(path, "{old-invalid");
            Rejected(store.Load());
            byte[] actual = Encoding.UTF8.GetBytes(rejected[i]);
            File.WriteAllBytes(path, actual); // Changed after Load: preserve the displaced file.
            store.Publish(Expected);
            Check(store.Load() == (Expected, null), "Save did not publish compatible settings");
            string[] backups = Directory.GetFiles(directory, "settings-rejected-*.json");
            Check(backups.Length == i + 1, "Rejected original backup missing");
            Check(backups.Any(backup => File.ReadAllBytes(backup).AsSpan().SequenceEqual(actual)), "Backup differs from displaced original");
        }
        Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "Save temporary leaked");
    });

    private static void FailedReplacementPreservesOriginal() => WithDirectory(directory =>
    {
        string path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, Valid);
        var original = File.ReadAllBytes(path);
        // Deny delete-sharing so the Windows atomic replacement must fail.
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try { new AlphaSettingsStore(directory).Publish(AlphaSettings.Defaults); }
            catch (IOException) { failed = true; }
            Check(failed, "Locked replacement unexpectedly succeeded");
            Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "Failed publication changed original");
        }
        Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "Failed save temporary leaked");
    });

    private static void OneBadValueCostsOnlyItsSetting()
    {
        foreach (var (text, expected) in new (string, AlphaSettings)[]
        {
            (Valid.Replace("175", "999", StringComparison.Ordinal), Expected with { Sensitivity = 100 }),
            (Valid.Replace("175", "175.5", StringComparison.Ordinal), Expected with { Sensitivity = 100 }),
            (Valid.Replace("\"sizeIndex\":2", "\"sizeIndex\":3", StringComparison.Ordinal), Expected with { SizeIndex = 0 }),
            (Valid.Replace("\"sizeIndex\":2,", "", StringComparison.Ordinal), Expected with { SizeIndex = 0 }),
            (Valid.Replace("true", "null", StringComparison.Ordinal), Expected with { InvertVertical = false }),
            // Half of a character pair is valid JSON, but no text.
            (Valid[..^1] + ",\"clouds\":\"\\ud800\",\"muted\":true}", Expected with { Muted = true }),
            (Valid[..^1] + ",\"clouds\":\"Storm\",\"rain\":true,\"brightness\":900,\"effectsVolume\":0.5}", Expected with { Sky = new(Rain: true), EffectsVolume = 0.5f }),
            (Valid[..^1] + ",\"autosave\":0,\"sea\":0,\"keys\":{\"Dig\":\"G\"}}", Expected with { Keys = KeyBindings.Standard.With(GameKey.Dig, Groundwork.Core.InputControl.G) }),
        })
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            var (value, notice) = AlphaSettingsStore.LoadFrom(stream);
            Check(value == expected && notice?.Contains("Original preserved", StringComparison.Ordinal) == true, $"{text}: {value}, {notice}");
        }
        KeepsTheOthers(Load(""","keys":{"Dig":"\ud800"}}"""));
        // A name that is no text makes the whole file doubtful, but it never stops the game.
        Rejected(Load(""","\ud800":1}"""));
        Rejected(Load(""","keys":{"\ud800":"G"}}"""));
        using var both = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + ",\"muted\":1,\"keys\":[]}"));
        Check(AlphaSettingsStore.LoadFrom(both) is { Value: var kept, Notice: { } reason } && kept == Expected && reason.Contains("keys", StringComparison.Ordinal), "Bad keys and a bad value are both named");

        static (AlphaSettings Value, string? Notice) Load(string more)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Valid[..^1] + more));
            return AlphaSettingsStore.LoadFrom(stream);
        }
    }

    /// <summary>The added value was wrong, and every other setting of <see cref="Valid"/> is still there.</summary>
    private static void KeepsTheOthers((AlphaSettings Value, string? Notice) result) =>
        Check(result.Value == Expected && !string.IsNullOrWhiteSpace(result.Notice), $"One wrong value changed other settings or gave no notice: {result}");
    private static void Rejected((AlphaSettings Value, string? Notice) result) =>
        Check(result.Value == AlphaSettings.Defaults && !string.IsNullOrWhiteSpace(result.Notice), "Rejected input did not recover with defaults and notice");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void WithDirectory(Action<string> run)
    {
        string directory = Path.Combine(Path.GetTempPath(), "wyu-settings-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { run(directory); }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class GeneratedStream(long length, string prefix, int chunk, long throwAfter = long.MaxValue) : Stream
    {
        private readonly byte[] _prefix = Encoding.UTF8.GetBytes(prefix);
        internal long BytesRead { get; private set; }
        public override int Read(Span<byte> buffer)
        {
            if (BytesRead >= throwAfter) throw new IOException("Injected read failure");
            int count = (int)Math.Min(Math.Min(buffer.Length, chunk), length - BytesRead);
            for (int i = 0; i < count; i++)
                buffer[i] = BytesRead + i < _prefix.Length ? _prefix[(int)(BytesRead + i)] : (byte)' ';
            BytesRead += count;
            return count;
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0; // A pre-read snapshot does not describe subsequent bytes.
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
