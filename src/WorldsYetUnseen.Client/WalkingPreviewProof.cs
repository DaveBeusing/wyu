namespace WorldsYetUnseen.Client;

internal static class WalkingPreviewProof
{
    internal static int Run()
    {
        try
        {
            Console.WriteLine(VolumeExploration.VerifyFirstStepsPreparation());
            Console.WriteLine(VolumeExploration.VerifyWorldPreparation());
            RetainedExactSlideProof.VerifyLocalPaths();
            WalkingBudgetReceiptProof.Verify();
            GameHost.VerifyCapturedWalkingBudgetRegression();
            GameHost.VerifyCapturedReturnWalkingBudgetRegression();
            GameHost.VerifyFlightView();
            GameHost.VerifyTakeoffTerrainPrebuild();
            GameHost.VerifyNearFlightFrames();
            GameHost.VerifyFlightRecording();
            GameHost.VerifyEditLimit();
            GameHost.VerifyGroundStone();
            GameHost.VerifyLongSession();
            GameHost.VerifyFeatureSoak();
            GameHost.VerifyWalkAhead();
            GameHost.VerifyCaveFall();
            GameHost.VerifyCaveDigging();
            GameHost.VerifyCaveStones();
            GameHost.VerifySolidProps();
            BiomeBudgetProof.Run();
            var root = Path.Combine(Path.GetTempPath(), "wyu-walking-preview-contract");
            var options = WalkingPreviewOptions.Parse(["--walking-preview", root]);
            Require(options.Root == Path.GetFullPath(root) &&
                options.SettingsDirectory == Path.Combine(options.Root, "settings") &&
                options.SaveRoot == Path.Combine(options.Root, "worlds", "v2"), "Isolated namespace mapping changed.");
            Require(options.Aurora.FreeTestWorld && options.Aurora.PreviewExactWalking && !options.Aurora.PreviewCertifiedWalking &&
                options.Aurora.WalkingPolicy == Groundwork.Voxels.VolumeWalkingPolicy.ExactSlide,
                "Walking preview did not select the opt-in ExactSlide policy.");
            Require(new VolumeAuroraOptions().WalkingPolicy == Groundwork.Voxels.VolumeWalkingPolicy.None,
                "Ordinary Aurora walking default changed.");
            options.RequireHostMode(options.Aurora, options.SettingsDirectory, options.SaveRoot, true, false);
            foreach (var args in new string[][]
            {
                [], ["--walking-preview"], ["--walking-preview", ""], ["--walking-preview", "relative"],
                ["--walking-preview", "--volume-aurora"], ["--walking-preview", root, "--walking-preview"],
                ["--walking-preview", root, "--free-test-world"], ["--walking-preview", root, "--preview-clouds"],
                ["--walking-preview", root + "\0"],
                // Only Windows refuses this file name.
            }.Concat(OperatingSystem.IsWindows() ? [["--walking-preview", Path.Combine(root, "invalid*name")]] : []))
            {
                var rejected = false;
                try { _ = WalkingPreviewOptions.Parse(args); } catch (ArgumentException) { rejected = true; }
                Require(rejected, "Malformed or mixed walking CLI was accepted.");
            }
            // Every rejected host call must complete before creating a window, runtime or directory.
            var invalid = new Func<Task>[]
            {
                () => Host(aurora: new(FreeTestWorld: true)),
                () => Host(aurora: options.Aurora with { PreviewClouds = true }),
                () => Host(freeTest: false), () => Host(settings: "wrong"), () => Host(saves: "wrong"),
                () => GameHost.RunExplorationAsync(null, false, null, default, volumeAurora: options.Aurora,
                    freeTestWorld: true, walkingPreview: options),
                () => Host(smoke: 42), () => Host(warp: true), () => Host(saveSmoke: "init"),
                () => Host(flight: true), () => Host(cave: "init"), () => Host(craft: true),
                () => Host(loose: true), () => Host(tree: true), () => Host(twilight: true),
                () => Host(construction: true), () => Host(motion: true), () => Host(measure: true),
                () => Host(edit: TerrainEditFeedbackMode.Automated),
                () => GameHost.RunExplorationAsync(null, false, null, default, saveRoot: options.SaveRoot,
                    volumeAurora: options.Aurora, freeTestWorld: true),
            };
            foreach (var call in invalid)
            {
                var rejected = false;
                try { call().GetAwaiter().GetResult(); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "Incompatible host mode bypassed the pre-startup guard.");
            }
            Console.WriteLine("PASS: isolated walking CLI/root/policy and 20 pre-startup host refusals. Native walking and installed qualification remain open.");
            return 0;

            Task Host(VolumeAuroraOptions? aurora = null, bool freeTest = true, string? settings = null,
                string? saves = null, ulong? smoke = null, bool warp = false, string? saveSmoke = null,
                bool flight = false, string? cave = null, bool craft = false, bool loose = false, bool tree = false,
                bool twilight = false, bool construction = false, bool motion = false, bool measure = false,
                TerrainEditFeedbackMode edit = TerrainEditFeedbackMode.None) =>
                GameHost.RunExplorationAsync(smoke, warp, null, default,
                    settingsDirectory: settings ?? options.SettingsDirectory, saveRoot: saves ?? options.SaveRoot,
                    saveSmoke: saveSmoke, flightSmoke: flight, caveSmoke: cave, freeTestWorld: freeTest,
                    constructionContinue: construction, constructionMotion: motion, constructionMeasure: measure,
                    terrainEditProof: edit, twilightPreview: twilight, modularCraft: craft, looseBodies: loose,
                    treeMaterialPreview: tree, volumeAurora: aurora ?? options.Aurora, walkingPreview: options);
        }
        catch (Exception failure) { Console.Error.WriteLine(failure); return 1; }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
