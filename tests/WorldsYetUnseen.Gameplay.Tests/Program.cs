using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class Program
{
    private const DepositMask AllDeposits = DepositMask.West | DepositMask.Seam | DepositMask.East;

    private static int Main(string[] args)
    {
        if (args is ["--previews", var pictures])
            return GamePagePictures.Write(pictures);
        (string Name, Action Run)[] inventory =
        [
            (nameof(InventoryTests.LoadAndRecovery), InventoryTests.LoadAndRecovery),
            (nameof(InventoryTests.TransfersAndSupport), InventoryTests.TransfersAndSupport),
            (nameof(InventoryTests.SaveBudgetRelief), InventoryTests.SaveBudgetRelief),
            (nameof(InventoryTests.GroundMovesStone), InventoryTests.GroundMovesStone),
        ];
        (string Name, Action Run)[] construction =
        [
            (nameof(ConstructionTests.GridAndOrientations), ConstructionTests.GridAndOrientations),
            (nameof(ConstructionTests.OverlapMatchesEveryPair), ConstructionTests.OverlapMatchesEveryPair),
            (nameof(ConstructionTests.AtomicOwnershipAndOverlap), ConstructionTests.AtomicOwnershipAndOverlap),
            (nameof(ConstructionTests.RecordLimitsAndRestoreValidation), ConstructionTests.RecordLimitsAndRestoreValidation),
        ];
        (string Name, Action Run)[] wrecks =
        [
            (nameof(WreckTests.CrashesLeaveTheRestOfTheWorldAlone), WreckTests.CrashesLeaveTheRestOfTheWorldAlone),
            (nameof(WreckTests.TenThousandSeedsLieInTheGround), WreckTests.TenThousandSeedsLieInTheGround),
            (nameof(WreckTests.SitesLieOnTheirOwnGround), WreckTests.SitesLieOnTheirOwnGround),
            (nameof(WreckTests.CratersAreTheSameOnEveryProcessor), WreckTests.CratersAreTheSameOnEveryProcessor),
            (nameof(WreckTests.CrashesStayTheSameUnderTheirVersion), WreckTests.CrashesStayTheSameUnderTheirVersion),
        ];
        (string Name, Action Run)[] outposts =
        [
            (nameof(RuinWearTests.WearStaysAtItsParts), RuinWearTests.WearStaysAtItsParts),
            (nameof(RuinWearTests.EachClimateAgesInItsOwnWay), RuinWearTests.EachClimateAgesInItsOwnWay),
            (nameof(OutpostTests.TenThousandSeedsStandAndCanBeWalked), OutpostTests.TenThousandSeedsStandAndCanBeWalked),
            (nameof(OutpostTests.BrokenOutpostsAreNoticed), OutpostTests.BrokenOutpostsAreNoticed),
            (nameof(OutpostTests.EveryDirectionFindsTheSameOutposts), OutpostTests.EveryDirectionFindsTheSameOutposts),
            (nameof(OutpostTests.PlansStayTheSameUnderTheirVersion), OutpostTests.PlansStayTheSameUnderTheirVersion),
            (nameof(OutpostTests.AskingForTheGroundAllocatesNothing), OutpostTests.AskingForTheGroundAllocatesNothing),
            (nameof(OutpostTests.PartsAndCratesGiveTheirItemsOnce), OutpostTests.PartsAndCratesGiveTheirItemsOnce),
            (nameof(OutpostTests.APlayerWalksIntoEveryRoom), OutpostTests.APlayerWalksIntoEveryRoom),
        ];
        (string Name, Action Run)[] power =
        [
            (nameof(BaseTests.EveryBlockHasItsSizeAndCost), BaseTests.EveryBlockHasItsSizeAndCost),
            (nameof(BaseTests.DevicesCablesAndCostsChangeTogether), BaseTests.DevicesCablesAndCostsChangeTogether),
            (nameof(BaseTests.RefusalsChangeNothing), BaseTests.RefusalsChangeNothing),
            (nameof(PowerTests.StartingValuesGiveTheDocumentedStart), PowerTests.StartingValuesGiveTheDocumentedStart),
            (nameof(PowerTests.EveryStepBalancesForAnyCallLengthAndBuildOrder), PowerTests.EveryStepBalancesForAnyCallLengthAndBuildOrder),
            (nameof(PowerTests.NetworksStaySeparateAndShortageKeepsProgress), PowerTests.NetworksStaySeparateAndShortageKeepsProgress),
            (nameof(PowerTests.TransfersAndRemovalMoveEveryItemOnce), PowerTests.TransfersAndRemovalMoveEveryItemOnce),
            (nameof(PowerTests.LimitsAndRestoredStatesAreChecked), PowerTests.LimitsAndRestoredStatesAreChecked),
            (nameof(WorkbenchTests.AChestTakesItsTimeAndMaterial), WorkbenchTests.AChestTakesItsTimeAndMaterial),
            (nameof(WorkbenchTests.AModuleTakesItsTimeAndMaterial), WorkbenchTests.AModuleTakesItsTimeAndMaterial),
            (nameof(WorkbenchTests.AShortageSlowsAndKeepsTheWork), WorkbenchTests.AShortageSlowsAndKeepsTheWork),
            (nameof(WorkbenchTests.NoMaterialAppearsOrVanishes), WorkbenchTests.NoMaterialAppearsOrVanishes),
            (nameof(WorkbenchTests.RefusalsAndDamagedBenchesAreFound), WorkbenchTests.RefusalsAndDamagedBenchesAreFound),
            (nameof(HeaterTests.AHeaterFollowsTheDocumentedTimes), HeaterTests.AHeaterFollowsTheDocumentedTimes),
            (nameof(HeaterTests.HeatersShareAShortageAndIgnoreTheCallLength), HeaterTests.HeatersShareAShortageAndIgnoreTheCallLength),
            (nameof(HeaterTests.HeatWarmsTheAirWithinItsLimits), HeaterTests.HeatWarmsTheAirWithinItsLimits),
            (nameof(HeaterTests.ClosedRoomsAreFound), HeaterTests.ClosedRoomsAreFound),
            (nameof(HeaterTests.ALongRoomIsTheSameFromEveryPlace), HeaterTests.ALongRoomIsTheSameFromEveryPlace),
            (nameof(HeaterTests.AWallOnAnotherGridStaysClosed), HeaterTests.AWallOnAnotherGridStaysClosed),
            (nameof(HeaterTests.TheSearchKeepsItsBudget), HeaterTests.TheSearchKeepsItsBudget),
        ];
        (string Name, Action Run)[] swimming =
        [
            (nameof(SwimmingTests.APlayerSettlesAtTheSurface), SwimmingTests.APlayerSettlesAtTheSurface),
            (nameof(SwimmingTests.DeepWaterBreaksAFallAndShallowWaterDoesNot), SwimmingTests.DeepWaterBreaksAFallAndShallowWaterDoesNot),
            (nameof(SwimmingTests.EveryBeachLeadsOut), SwimmingTests.EveryBeachLeadsOut),
            (nameof(SwimmingTests.InputDivesAndRises), SwimmingTests.InputDivesAndRises),
            (nameof(SwimmingTests.DryGroundChangesNothing), SwimmingTests.DryGroundChangesNothing),
            (nameof(SwimmingTests.AirLastsForTheDocumentedTime), SwimmingTests.AirLastsForTheDocumentedTime),
            (nameof(SwimmingTests.ColdWaterCoolsFasterThanAir), SwimmingTests.ColdWaterCoolsFasterThanAir),
            (nameof(SwimmingTests.InvalidValuesAreRejected), SwimmingTests.InvalidValuesAreRejected),
        ];
        (string Name, Action Run)[] summitSea =
        [
            (nameof(SummitSeaTests.IdentityIsFrozen), SummitSeaTests.IdentityIsFrozen),
            (nameof(SummitSeaTests.StartsAreFrozen), SummitSeaTests.StartsAreFrozen),
            (nameof(SummitSeaTests.SeedsStartDryAndLevel), () => SummitSeaTests.SeedsStartDryAndLevel(args.Contains("--summit-sea-only", StringComparer.Ordinal) ? 256 : 48)),
            (nameof(SummitSeaTests.NearFarAndOrbitAgree), SummitSeaTests.NearFarAndOrbitAgree),
            (nameof(SummitSeaTests.CoastsAndSnowFieldsFromOrbitAreThoseOnTheGround), SummitSeaTests.CoastsAndSnowFieldsFromOrbitAreThoseOnTheGround),
            (nameof(SummitSeaTests.OriginOrderAndThreadsDoNotChangeTheClimate), SummitSeaTests.OriginOrderAndThreadsDoNotChangeTheClimate),
            (nameof(SummitSeaTests.LakesHoldWaterAboveTheSea), SummitSeaTests.LakesHoldWaterAboveTheSea),
            (nameof(SummitSeaTests.PlantsFollowTheClimate), SummitSeaTests.PlantsFollowTheClimate),
            (nameof(SummitSeaTests.GroundCoverFollowsTheClimate), SummitSeaTests.GroundCoverFollowsTheClimate),
            (nameof(SummitSeaTests.SmallThingsFollowTheClimate), SummitSeaTests.SmallThingsFollowTheClimate),
            (nameof(ReferenceGrovesTests.TreesFormGroupsAndClearings), ReferenceGrovesTests.TreesFormGroupsAndClearings),
        ];
        (string Name, Action Run)[] survival =
        [
            (nameof(SurvivalTests.FallsCostTheDocumentedHealth), SurvivalTests.FallsCostTheDocumentedHealth),
            (nameof(SurvivalTests.HealthRecoversAfterRest), SurvivalTests.HealthRecoversAfterRest),
            (nameof(SurvivalTests.ColdAndHeatFollowTheDocumentedTimes), SurvivalTests.ColdAndHeatFollowTheDocumentedTimes),
            (nameof(SurvivalTests.NoTemperatureHoldsThePlayerExhausted), SurvivalTests.NoTemperatureHoldsThePlayerExhausted),
            (nameof(SurvivalTests.ADayInEachRegionIsAsDangerousAsPlanned), SurvivalTests.ADayInEachRegionIsAsDangerousAsPlanned),
            (nameof(SurvivalTests.CallLengthDoesNotChangeTheResult), SurvivalTests.CallLengthDoesNotChangeTheResult),
            (nameof(SurvivalTests.TemperatureFollowsPlaceAndTime), SurvivalTests.TemperatureFollowsPlaceAndTime),
            (nameof(SurvivalTests.OnlyAWornCoatWarms), SurvivalTests.OnlyAWornCoatWarms),
            (nameof(SurvivalTests.InvalidValuesAreRejected), SurvivalTests.InvalidValuesAreRejected),
        ];
        (string Name, Action Run)[] hud =
        [
            (nameof(HudTests.VitalsFollowTheRulesAtTheirLimits), HudTests.VitalsFollowTheRulesAtTheirLimits),
            (nameof(HudTests.TheSidebarKeepsItsWords), HudTests.TheSidebarKeepsItsWords),
            (nameof(HudTests.PlacesAgreeWithTheBearing), HudTests.PlacesAgreeWithTheBearing),
            (nameof(HudTests.AnUnchangedStateAllocatesNothing), HudTests.AnUnchangedStateAllocatesNothing),
        ];
        (string Name, Action Run)[] craft =
        [
            (nameof(ModularCraftTests.AggregateFixtureAndGrid), ModularCraftTests.AggregateFixtureAndGrid),
            (nameof(ModularCraftTests.ManualActuatorsProducePhysicalWrenches), ModularCraftTests.ManualActuatorsProducePhysicalWrenches),
            (nameof(ModularCraftTests.CompletionStagesMotionAndDebitTogether), ModularCraftTests.CompletionStagesMotionAndDebitTogether),
            (nameof(ModularCraftTests.InvalidAndInsufficientReserveStayBounded), ModularCraftTests.InvalidAndInsufficientReserveStayBounded),
            (nameof(InstrumentReadingTests.TurnRatesFollowTheKeys), InstrumentReadingTests.TurnRatesFollowTheKeys),
            (nameof(InstrumentReadingTests.ChargeNamesWhatTheDrivesCanDo), InstrumentReadingTests.ChargeNamesWhatTheDrivesCanDo),
            (nameof(InstrumentReadingTests.EveryLegHasItsName), InstrumentReadingTests.EveryLegHasItsName),
        ];
        (string Name, Action Run)[] clouds = [(nameof(ReferenceCloudWeatherTests.RecipesAndClock), ReferenceCloudWeatherTests.RecipesAndClock),
            (nameof(ReferenceCloudWeatherContinuityTests.FormationsChangeWithoutJumpsThroughDayAndRegions), ReferenceCloudWeatherContinuityTests.FormationsChangeWithoutJumpsThroughDayAndRegions),
            (nameof(ReferenceCloudWeatherContinuityTests.PacingRestoreAndRevisitKeepTheRecipe), ReferenceCloudWeatherContinuityTests.PacingRestoreAndRevisitKeepTheRecipe),
            (nameof(ReferenceCloudLayersTests.GeneraKeepTheirRealLevels), ReferenceCloudLayersTests.GeneraKeepTheirRealLevels),
            (nameof(ReferenceCloudLayersTests.EachWeatherHasItsSky), ReferenceCloudLayersTests.EachWeatherHasItsSky),
            (nameof(ReferenceCloudLayersTests.WeatherMorphsWithoutJumps), ReferenceCloudLayersTests.WeatherMorphsWithoutJumps),
            (nameof(ReferenceCloudLayersTests.DriftFollowsTheWindOnAnyClock), ReferenceCloudLayersTests.DriftFollowsTheWindOnAnyClock),
            (nameof(ReferenceCloudWeatherTests.EachFormationLeadsInItsWeather), ReferenceCloudWeatherTests.EachFormationLeadsInItsWeather),
            (nameof(ReferenceGroundMistTests.DawnMistInMoistLowlandOnly), ReferenceGroundMistTests.DawnMistInMoistLowlandOnly),
            (nameof(ReferenceGroundMistTests.ComparisonWorldsKeepTheirProfiles), ReferenceGroundMistTests.ComparisonWorldsKeepTheirProfiles),
            (nameof(ReferenceGroundMistTests.OpticalWeatherChangesSlowlyAndRestores), ReferenceGroundMistTests.OpticalWeatherChangesSlowlyAndRestores),
            (nameof(ReferenceGroundMistTests.DistanceFogFollowsTheSlowWeather), ReferenceGroundMistTests.DistanceFogFollowsTheSlowWeather),
            (nameof(ReferenceGroundMistTests.MistChangesWithoutJumps), ReferenceGroundMistTests.MistChangesWithoutJumps),
            (nameof(ReferenceGroundMistTests.InvalidInputsAreRejected), ReferenceGroundMistTests.InvalidInputsAreRejected),
            (nameof(RainTests.ShowersStayOccasionalAndSoft), RainTests.ShowersStayOccasionalAndSoft),
            (nameof(RainTests.RainFallsOnlyFromRainCloudsAndBelowThem), RainTests.RainFallsOnlyFromRainCloudsAndBelowThem),
            (nameof(RainTests.GroundSoaksInRainAndDriesSlowly), RainTests.GroundSoaksInRainAndDriesSlowly),
            (nameof(RainTests.RoofsCavesAndHolesDecideWhereRainEnds), RainTests.RoofsCavesAndHolesDecideWhereRainEnds),
            (nameof(RainTests.ALongWalkKeepsTheMapKnown), RainTests.ALongWalkKeepsTheMapKnown),
            (nameof(RainTests.HeightsForThePictureFollowTheMap), RainTests.HeightsForThePictureFollowTheMap),
            (nameof(RainTests.UnknownPlacesStayDryAndWorkStaysBounded), RainTests.UnknownPlacesStayDryAndWorkStaysBounded)];
        (string Name, Action Run)[] climate =
        [
            (nameof(ReferenceClimateTests.ZonesFollowLatitudeAndHeight), ReferenceClimateTests.ZonesFollowLatitudeAndHeight),
            (nameof(ReferenceClimateTests.EveryZoneAppearsAndBlends), ReferenceClimateTests.EveryZoneAppearsAndBlends),
            (nameof(ReferenceClimateTests.NeighboursNeverJump), ReferenceClimateTests.NeighboursNeverJump),
            (nameof(ReferenceClimateTests.ForestsShadeTheirFloor), ReferenceClimateTests.ForestsShadeTheirFloor),
            (nameof(ReferenceClimateTests.OrderThreadsAndHistoryDoNotMatter), ReferenceClimateTests.OrderThreadsAndHistoryDoNotMatter),
            (nameof(ReferenceClimateTests.WarmPlacesDoNotAllocate), ReferenceClimateTests.WarmPlacesDoNotAllocate),
            (nameof(ReferenceClimateTests.SnowRockAndShoresColorTheGround), ReferenceClimateTests.SnowRockAndShoresColorTheGround),
            (nameof(ReferenceClimateTests.SlopesShowEarthAndLayersOfRock), ReferenceClimateTests.SlopesShowEarthAndLayersOfRock),
            (nameof(ReferenceClimateTests.ShoresHaveWetSandDriftLinesAndSeaweed), ReferenceClimateTests.ShoresHaveWetSandDriftLinesAndSeaweed),
            (nameof(ReferenceClimateTests.RainTurnsToSnowInTheCold), ReferenceClimateTests.RainTurnsToSnowInTheCold),
            (nameof(ReferenceClimateSurfaceCacheTests.SurfaceNormalsMatchTheUnchangedLevelFormula), ReferenceClimateSurfaceCacheTests.SurfaceNormalsMatchTheUnchangedLevelFormula),
            (nameof(ReferenceClimateSurfaceCacheTests.ExplicitLevelsInvalidateRememberedNormals), ReferenceClimateSurfaceCacheTests.ExplicitLevelsInvalidateRememberedNormals),
            (nameof(ReferenceClimateSurfaceCacheTests.CollidingPositionsEvictTheWholeSurfaceKey), ReferenceClimateSurfaceCacheTests.CollidingPositionsEvictTheWholeSurfaceKey),
            (nameof(ReferenceClimateSurfaceCacheTests.OwnersAndFourThreadsKeepSurfaceResultsSeparate), ReferenceClimateSurfaceCacheTests.OwnersAndFourThreadsKeepSurfaceResultsSeparate),
            (nameof(ReferenceClimateSurfaceCacheTests.WarmSurfaceQueriesAllocateNoCallingThreadBytes), ReferenceClimateSurfaceCacheTests.WarmSurfaceQueriesAllocateNoCallingThreadBytes),
            (nameof(ReferenceClimateSurfaceCacheTests.WorldsWithoutClimateKeepTheirSurfaceColors), ReferenceClimateSurfaceCacheTests.WorldsWithoutClimateKeepTheirSurfaceColors),
        ];
        (string Name, Action Run)[] connected =
        [
            (nameof(ConnectedPlanetTests.RecipeIdentities), ConnectedPlanetTests.RecipeIdentities),
            (nameof(ConnectedPlanetTests.SeamsOnlyReplaceTheRockOfOre), ConnectedPlanetTests.SeamsOnlyReplaceTheRockOfOre),
            (nameof(ConnectedPlanetTests.OnlyEditsAboveThePlayerMoveTheStartOfTheLook), ConnectedPlanetTests.OnlyEditsAboveThePlayerMoveTheStartOfTheLook),
            (nameof(ConnectedPlanetTests.TakeoffHoldsTellThePlayerWhatToDo), ConnectedPlanetTests.TakeoffHoldsTellThePlayerWhatToDo),
            (nameof(ConnectedPlanetTests.PublishedSpawnWalkAndLanding), ConnectedPlanetTests.PublishedSpawnWalkAndLanding),
            (nameof(CaveMouthTests.ClosedMouthsAreFoundAndOpenedByOneHole), CaveMouthTests.ClosedMouthsAreFoundAndOpenedByOneHole),
            (nameof(CaveMouthTests.DrawnSeedsHaveAWayIn), CaveMouthTests.DrawnSeedsHaveAWayIn),
            (nameof(CaveExitTests.RockColorsShowMaterialAndShape), CaveExitTests.RockColorsShowMaterialAndShape),
            (nameof(CaveExitTests.CaveFloorsAndCeilingsDiffer), CaveExitTests.CaveFloorsAndCeilingsDiffer),
            (nameof(CaveExitTests.OreRunsIntoTheRockAroundIt), CaveExitTests.OreRunsIntoTheRockAroundIt),
            (nameof(CaveExitTests.RocksRunIntoEachOther), CaveExitTests.RocksRunIntoEachOther),
            (nameof(CaveExitTests.OpenPitsKeepTheDaylight), CaveExitTests.OpenPitsKeepTheDaylight),
            (nameof(CaveExitTests.SurfaceIsNotUnderground), CaveExitTests.SurfaceIsNotUnderground),
            (nameof(CaveExitTests.DeepShaftLeadsBackToTheSurface), CaveExitTests.DeepShaftLeadsBackToTheSurface),
            (nameof(CaveExitTests.TightPlacesLeadBackToTheSurface), CaveExitTests.TightPlacesLeadBackToTheSurface),
            (nameof(CaveExitTests.ChangedTerrainChangesTheRoute), CaveExitTests.ChangedTerrainChangesTheRoute),
            (nameof(SpawnSearchTests.FirstPlacesKeepTheirOrder), SpawnSearchTests.FirstPlacesKeepTheirOrder),
            (nameof(SpawnSearchTests.SteepSeedsFindAStart), SpawnSearchTests.SteepSeedsFindAStart),
            (nameof(OreScannerTests.ScannerFindsTheNearestOreInRange), OreScannerTests.ScannerFindsTheNearestOreInRange),
            (nameof(OreScannerTests.ScannerStopsAtItsReach), OreScannerTests.ScannerStopsAtItsReach),
            (nameof(OreScannerTests.DepositsAreFoundInOnePass), OreScannerTests.DepositsAreFoundInOnePass),
            (nameof(TerrainDiggingTests.OnlyAFittedModuleDigsLargeHoles), TerrainDiggingTests.OnlyAFittedModuleDigsLargeHoles),
            (nameof(HomeBeaconTests.BeaconShowsTheWayHome), HomeBeaconTests.BeaconShowsTheWayHome),
            (nameof(HomeBeaconTests.BeaconMarksTheRealStart), HomeBeaconTests.BeaconMarksTheRealStart),
        ];
        (string Name, Action Run)[] viewpoints =
        [
            (nameof(ReferenceViewpointTests.RidgesStandBehindLowerGround), ReferenceViewpointTests.RidgesStandBehindLowerGround),
            (nameof(ReferenceViewpointTests.StartsAndTakeoffPadsArePublished), ReferenceViewpointTests.StartsAndTakeoffPadsArePublished),
            (nameof(ReferenceViewpointTests.WalkBetweenViewpoints), ReferenceViewpointTests.WalkBetweenViewpoints),
            (nameof(ReferenceViewpointTests.OpenGroundDoesNotHoldThePlayer), ReferenceViewpointTests.OpenGroundDoesNotHoldThePlayer),
            (nameof(ReferenceViewpointTests.SteepGroundStillStopsThePlayer), ReferenceViewpointTests.SteepGroundStillStopsThePlayer),
            (nameof(ReferenceViewpointTests.SteepEdgesDoNotFreezeThePlayer), ReferenceViewpointTests.SteepEdgesDoNotFreezeThePlayer),
            (nameof(ReferenceViewpointTests.CaveSurfaceDoesNotHoldThePlayer), ReferenceViewpointTests.CaveSurfaceDoesNotHoldThePlayer),
            (nameof(SummitSeaViewpointTests.ViewpointsAreConfirmedStarts), SummitSeaViewpointTests.ViewpointsAreConfirmedStarts),
            (nameof(SummitSeaViewpointTests.ViewpointsShowTheirLandscape), SummitSeaViewpointTests.ViewpointsShowTheirLandscape),
            (nameof(SummitSeaViewpointTests.LightAndWeatherFitTheViewpoints), SummitSeaViewpointTests.LightAndWeatherFitTheViewpoints),
            (nameof(SummitSeaViewpointTests.BaseStandsInFrontOfItsViewpoint), SummitSeaViewpointTests.BaseStandsInFrontOfItsViewpoint),
            (nameof(SummitSeaViewpointTests.FrameTimesUseTheEndOfTheLastGame), SummitSeaViewpointTests.FrameTimesUseTheEndOfTheLastGame),
            (nameof(WalkingGapTests.SteepGroundAndWallsDoNotTrapThePlayer), WalkingGapTests.SteepGroundAndWallsDoNotTrapThePlayer),
            (nameof(WalkingGapTests.LeaningWallsAreNotClimbed), WalkingGapTests.LeaningWallsAreNotClimbed),
        ];
        var previewOnly = args.Contains("--twilight-preview-only", StringComparer.Ordinal);
        (string Name, Action Run)[] twilight =
        [
            (nameof(ReferenceDaylightTests.ProcessOptIn), () => ReferenceDaylightTests.ProcessOptIn(previewOnly)),
            (nameof(ReferenceDaylightTests.DarkNightsAndWarmTwilight), ReferenceDaylightTests.DarkNightsAndWarmTwilight),
            (nameof(ReferenceDaylightTests.ContinuousBoundedAndAllocationFree), ReferenceDaylightTests.ContinuousBoundedAndAllocationFree),
            (nameof(ReferenceDaylightTests.ClockAndRestoreParity), ReferenceDaylightTests.ClockAndRestoreParity),
            (nameof(ReferenceDaylightTests.PresetSunOverridesClockWithoutChangingWeather), ReferenceDaylightTests.PresetSunOverridesClockWithoutChangingWeather),
        ];
        (string Name, Action Run)[] compass =
        [
            (nameof(CompassBearingTests.CompassAgreesWithTheBearingInWords), CompassBearingTests.CompassAgreesWithTheBearingInWords),
            (nameof(CompassBearingTests.TheSunRisesInTheEast), CompassBearingTests.TheSunRisesInTheEast),
        ];
        (string Name, Action Run)[] console =
        [
            (nameof(WorldConsoleTests.KeysEditCompleteAndRecall), WorldConsoleTests.KeysEditCompleteAndRecall),
            (nameof(WorldConsoleTests.SelectionsAreCopiedCutAndReplaced), WorldConsoleTests.SelectionsAreCopiedCutAndReplaced),
            (nameof(WorldConsoleTests.PastedLinesWaitForEnter), WorldConsoleTests.PastedLinesWaitForEnter),
            (nameof(WorldConsoleTests.UnsuitableTextIsRefusedWhole), WorldConsoleTests.UnsuitableTextIsRefusedWhole),
            (nameof(WorldConsoleTests.PagesScrollWithinTheText), WorldConsoleTests.PagesScrollWithinTheText),
        ];
        (string Name, Action Run)[] pack =
        [
            (nameof(PackScreenTests.EveryActionHasItsKey), PackScreenTests.EveryActionHasItsKey),
            (nameof(PackScreenTests.AnOverloadIsConfirmedForWhatWasShown), PackScreenTests.AnOverloadIsConfirmedForWhatWasShown),
            (nameof(PackScreenTests.TheSelectionStaysWithItsStack), PackScreenTests.TheSelectionStaysWithItsStack),
            (nameof(PackScreenTests.EveryContainerInReachCanBeChosen), PackScreenTests.EveryContainerInReachCanBeChosen),
            (nameof(PackScreenTests.TheMouseSelectsAndMoves), PackScreenTests.TheMouseSelectsAndMoves),
            (nameof(PackScreenTests.ThePresentPanelShowsTheSelection), PackScreenTests.ThePresentPanelShowsTheSelection),
            (nameof(PackScreenTests.NoOrderOfKeysLosesAThing), PackScreenTests.NoOrderOfKeysLosesAThing),
            (nameof(PackScreenTests.AnUnchangedPackDoesNoWork), PackScreenTests.AnUnchangedPackDoesNoWork),
        ];
        (string Name, Action Run)[] work =
        [
            (nameof(WorkScreenTests.OrdersAreMadeTakenAndCanceled), WorkScreenTests.OrdersAreMadeTakenAndCanceled),
            (nameof(WorkScreenTests.ModulesAreFittedAndRemoved), WorkScreenTests.ModulesAreFittedAndRemoved),
            (nameof(WorkScreenTests.AFullBenchAndAShortageSayWhatHelps), WorkScreenTests.AFullBenchAndAShortageSayWhatHelps),
            (nameof(WorkScreenTests.WaypointsAreNamedFollowedAndDeleted), WorkScreenTests.WaypointsAreNamedFollowedAndDeleted),
            (nameof(WorkScreenTests.WaypointsNameEveryRefusal), WorkScreenTests.WaypointsNameEveryRefusal),
            (nameof(WorkScreenTests.TheMouseWorksBothScreens), WorkScreenTests.TheMouseWorksBothScreens),
            (nameof(GamePagePictures.EveryPageWorksWithOneDeviceAlone), GamePagePictures.EveryPageWorksWithOneDeviceAlone),
            (nameof(WorkScreenTests.EveryPageFitsEveryWindow), WorkScreenTests.EveryPageFitsEveryWindow),
            (nameof(WorkScreenTests.UnchangedScreensDoNoWork), WorkScreenTests.UnchangedScreensDoNoWork),
            (nameof(GamePagesTests.TheMouseMovesAStack), GamePagesTests.TheMouseMovesAStack),
            (nameof(GamePagesTests.NamesTakeTypedCharacters), GamePagesTests.NamesTakeTypedCharacters),
            (nameof(GamePagesTests.WithoutTheInterfaceOnlyWordsAndKeysStay), GamePagesTests.WithoutTheInterfaceOnlyWordsAndKeysStay),
            (nameof(BuildStripTests.DevicesShowTheirValuesAsBars), BuildStripTests.DevicesShowTheirValuesAsBars),
            (nameof(BuildStripTests.TheStripCountsWhatIsMissing), BuildStripTests.TheStripCountsWhatIsMissing),
            (nameof(BuildStripTests.TheSidebarKeepsTheWordsOfBuilding), BuildStripTests.TheSidebarKeepsTheWordsOfBuilding),
            (nameof(BuildStripTests.EveryStateFitsEveryWindow), BuildStripTests.EveryStateFitsEveryWindow),
        ];
        (string Name, Action Run)[] aurora =
        [
            (nameof(AuroraScheduleTests.CadenceAndStrength), AuroraScheduleTests.CadenceAndStrength),
            (nameof(AuroraScheduleTests.SkippedFramesAndClockBoundaries), AuroraScheduleTests.SkippedFramesAndClockBoundaries),
            (nameof(AuroraScheduleTests.NightVisibilityDoesNotScheduleEvents), AuroraScheduleTests.NightVisibilityDoesNotScheduleEvents),
            (nameof(AuroraScheduleTests.AmbientAndWarningsHaveDistinctActivity), AuroraScheduleTests.AmbientAndWarningsHaveDistinctActivity),
            (nameof(AuroraScheduleTests.PreviewPauseAndLargeTime), AuroraScheduleTests.PreviewPauseAndLargeTime),
            (nameof(AuroraScheduleTests.TimeSkipsAndTravelKeepTheEventPhase), AuroraScheduleTests.TimeSkipsAndTravelKeepTheEventPhase),
            (nameof(AuroraScheduleTests.InvalidInputsAreRejected), AuroraScheduleTests.InvalidInputsAreRejected),
        ];
        (string Name, Action Run)[] lightning =
        [
            (nameof(LightningTests.OnlyStormsHaveLightningAndItStaysBelowTheFlashLimit), LightningTests.OnlyStormsHaveLightningAndItStaysBelowTheFlashLimit),
            (nameof(LightningTests.BoltsStandStillInTheWorldAndPreferHighGround), LightningTests.BoltsStandStillInTheWorldAndPreferHighGround),
            (nameof(LightningTests.ThunderArrivesAfterItsBoltAndSurvivesALoad), LightningTests.ThunderArrivesAfterItsBoltAndSurvivesALoad),
            (nameof(LightningTests.ThunderIsSharpNearbyAndDullFarAwayAndInCaves), LightningTests.ThunderIsSharpNearbyAndDullFarAwayAndInCaves),
        ];
        (string Name, Action Run)[] wind =
        [
            (nameof(WindTests.WindFollowsWeatherAndStaysTheSameAfterALoad), WindTests.WindFollowsWeatherAndStaysTheSameAfterALoad),
            (nameof(WindTests.ReliefForestAndMorningCalmTheAir), WindTests.ReliefForestAndMorningCalmTheAir),
            (nameof(WindTests.GustsTravelWithTheWind), WindTests.GustsTravelWithTheWind),
        ];
        (string Name, Action Run)[] audio =
        [
            (nameof(GameplayAudioRecipesTests.PublishedMaterialMappingAndOwnership), GameplayAudioRecipesTests.PublishedMaterialMappingAndOwnership),
            (nameof(GameplayAudioRecipesTests.OriginalPcmIsBoundedRepeatableAndDistinct), GameplayAudioRecipesTests.OriginalPcmIsBoundedRepeatableAndDistinct),
            (nameof(GameplayAudioRecipesTests.CaveEnvelopeIsContinuousAndDoesNotChooseARegion), GameplayAudioRecipesTests.CaveEnvelopeIsContinuousAndDoesNotChooseARegion),
            (nameof(GameplayAudioRecipesTests.EngineFollowsThrustAndAir), GameplayAudioRecipesTests.EngineFollowsThrustAndAir),
            (nameof(GameplayAudioRecipesTests.CaveEnclosureFollowsTheGroundAboveIt), GameplayAudioRecipesTests.CaveEnclosureFollowsTheGroundAboveIt),
        ];
        (string Name, Action Run)[] tests = args.Contains("--cave-fallback-first-witness", StringComparer.Ordinal)
            ? [(nameof(ConnectedPlanetTests.CaveFallbackFirstWitness), ConnectedPlanetTests.CaveFallbackFirstWitness)] :
            args.Contains("--measure-terrain", StringComparer.Ordinal)
            ? [(nameof(TerrainCostMeasurement), () => TerrainCostMeasurement.Run(args.SkipWhile(static arg => arg != "--measure-terrain").Skip(1).FirstOrDefault()))] :
            args.Contains("--measure-cave-fallback", StringComparer.Ordinal)
            ? [(nameof(ConnectedPlanetTests.MeasureCaveFallback), ConnectedPlanetTests.MeasureCaveFallback)] :
            args.Contains("--cloud-weather-only", StringComparer.Ordinal) ? clouds :
            args.Contains("--connected-only", StringComparer.Ordinal) ? connected :
            args.Contains("--viewpoints-only", StringComparer.Ordinal) ? viewpoints :
            args.Contains("--wind-only", StringComparer.Ordinal) ? wind :
            args.Contains("--lightning-only", StringComparer.Ordinal) ? lightning :
            args.Contains("--audio-only", StringComparer.Ordinal) ? audio :
            args.Contains("--aurora-only", StringComparer.Ordinal) ? aurora :
            args.Contains("--climate-only", StringComparer.Ordinal) ? climate :
            args.Contains("--compass-only", StringComparer.Ordinal) ? compass :
            args.Contains("--console-only", StringComparer.Ordinal) ? console :
            args.Contains("--pack-only", StringComparer.Ordinal) ? pack :
            args.Contains("--work-only", StringComparer.Ordinal) ? work :
            args.Contains("--craft-only", StringComparer.Ordinal) ? craft :
            args.Contains("--construction-only", StringComparer.Ordinal) ? construction :
            args.Contains("--outposts-only", StringComparer.Ordinal) ? outposts :
            args.Contains("--wrecks-only", StringComparer.Ordinal) ? wrecks :
            args.Contains("--power-only", StringComparer.Ordinal) ? power :
            args.Contains("--swimming-only", StringComparer.Ordinal) ? swimming :
            args.Contains("--summit-sea-only", StringComparer.Ordinal) ? summitSea :
            args.Contains("--survival-only", StringComparer.Ordinal) ? survival :
            args.Contains("--hud-only", StringComparer.Ordinal) ? hud :
            args.Contains("--inventory-only", StringComparer.Ordinal) ? inventory :
            previewOnly ? twilight :
        [
            (nameof(FixedRouteRepeatsEveryCheckpoint), FixedRouteRepeatsEveryCheckpoint),
            (nameof(AllMiningOrdersConserveStone), AllMiningOrdersConserveStone),
            (nameof(RejectedActionsPreserveProgress), RejectedActionsPreserveProgress),
            (nameof(CapturedProgressSurvivesLaterActions), CapturedProgressSurvivesLaterActions),
            (nameof(ReferenceBiomeTests.TwoSeedParity), ReferenceBiomeTests.TwoSeedParity),
            (nameof(ReferenceBiomeSurfaceTests.NearFieldAndOrbitalSurfacesShareBiomes), ReferenceBiomeSurfaceTests.NearFieldAndOrbitalSurfacesShareBiomes),
            (nameof(ReferenceBiomeSurfaceTests.RenderOriginCameraAndOrderCannotChangeBiomes), ReferenceBiomeSurfaceTests.RenderOriginCameraAndOrderCannotChangeBiomes),
            (nameof(ReferenceBiomeSurfaceTests.PlantsOfFarHorizonFollowItsBiomes), ReferenceBiomeSurfaceTests.PlantsOfFarHorizonFollowItsBiomes),
            (nameof(ReferenceBiomeSurfaceTests.FarHorizonKeepsItsLook), ReferenceBiomeSurfaceTests.FarHorizonKeepsItsLook),
            (nameof(ReferenceWeatherTests.TransitionsAndBudget), ReferenceWeatherTests.TransitionsAndBudget),
            (nameof(ReferenceWeatherStatusTests.DenseFogHidesTheTerrainEdge), ReferenceWeatherStatusTests.DenseFogHidesTheTerrainEdge),
            (nameof(ReferenceWeatherStatusTests.DenseFogStaysThickAtHighStarts), ReferenceWeatherStatusTests.DenseFogStaysThickAtHighStarts),
            (nameof(ReferenceWeatherStatusTests.StatusNamesTheActiveChoice), ReferenceWeatherStatusTests.StatusNamesTheActiveChoice),
            (nameof(ReferenceWeatherDeterminismTests.ChangeRateIsBoundedThroughDayNightAndRegions), ReferenceWeatherDeterminismTests.ChangeRateIsBoundedThroughDayNightAndRegions),
            (nameof(ReferenceWeatherDeterminismTests.FramePacingCacheHistoryAndRestoreDoNotChangeWeather), ReferenceWeatherDeterminismTests.FramePacingCacheHistoryAndRestoreDoNotChangeWeather),
            (nameof(ReferenceWeatherDeterminismTests.OldSavesStartAtTheDocumentedNoonPhase), ReferenceWeatherDeterminismTests.OldSavesStartAtTheDocumentedNoonPhase),
            .. climate,
            .. twilight,
            .. compass,
            .. console,
            .. pack, .. work,
            .. aurora,
            .. clouds,
            .. audio,
            .. lightning,
            .. wind,
            (nameof(ReferencePlanetTests.SeedAudit), ReferencePlanetTests.SeedAudit),
            (nameof(ReferencePlanetTests.ChartContinuity), ReferencePlanetTests.ChartContinuity),
            (nameof(ReferencePlanetTests.PublishedSpawnAndLanding), ReferencePlanetTests.PublishedSpawnAndLanding),
            .. connected,
            .. viewpoints,
            .. inventory,
            .. construction,
            .. outposts,
            .. wrecks,
            .. power,
            .. swimming,
            .. summitSea,
            .. survival, ..hud,
            .. craft,
        ];
        if (args.Contains("--measure-construction", StringComparer.Ordinal))
            tests = [.. tests, (nameof(ConstructionTests.MeasureStaging), ConstructionTests.MeasureStaging)];
        if (args.Contains("--measure-power", StringComparer.Ordinal))
            tests = [.. tests, (nameof(PowerTests.MeasureFullSupply), PowerTests.MeasureFullSupply)];
        if (args.Contains("--measure-inventory", StringComparer.Ordinal))
            tests = [.. tests, (nameof(InventoryTests.MeasureMoves), InventoryTests.MeasureMoves)];
        var failed = 0;
        foreach (var (name, run) in tests)
        {
            try
            {
                run();
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine($"FAIL: {name}: {error.Message}");
            }
        }

        Console.WriteLine($"WYU gameplay: {tests.Length - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void FixedRouteRepeatsEveryCheckpoint()
    {
        var first = RunRoute();
        var second = RunRoute();
        for (var i = 0; i < first.Length; i++)
            Equal(first[i], second[i], $"replayed checkpoint {i}");
    }

    private static PrototypeProgress[] RunRoute()
    {
        PrototypeProgress start = default;
        Checkpoint(start, DepositMask.None, 0, 0, BeaconModule.Foundation, false);
        var west = Mine(start, Deposit.West);
        Checkpoint(west, DepositMask.West, 1, 0, BeaconModule.Foundation, false);
        var seam = Mine(west, Deposit.Seam);
        Checkpoint(seam, DepositMask.West | DepositMask.Seam, 2, 0, BeaconModule.Foundation, false);
        var east = Mine(seam, Deposit.East);
        Checkpoint(east, AllDeposits, 3, 0, BeaconModule.Foundation, false);
        var foundation = Build(east, BeaconModule.Foundation);
        Checkpoint(foundation, AllDeposits, 2, 1, BeaconModule.Mast, false);
        var mast = Build(foundation, BeaconModule.Mast);
        Checkpoint(mast, AllDeposits, 1, 2, BeaconModule.SignalHead, false);
        var head = Build(mast, BeaconModule.SignalHead);
        Checkpoint(head, AllDeposits, 0, 3, null, false);
        Equal(ActionResult.Applied, head.Activate(out var online), "activate complete beacon");
        Checkpoint(online, AllDeposits, 0, 3, null, true);
        return [start, west, seam, east, foundation, mast, head, online];
    }

    private static void AllMiningOrdersConserveStone()
    {
        Deposit[][] orders =
        [
            [Deposit.West, Deposit.Seam, Deposit.East],
            [Deposit.West, Deposit.East, Deposit.Seam],
            [Deposit.Seam, Deposit.West, Deposit.East],
            [Deposit.Seam, Deposit.East, Deposit.West],
            [Deposit.East, Deposit.West, Deposit.Seam],
            [Deposit.East, Deposit.Seam, Deposit.West],
        ];
        BeaconModule[] modules = [BeaconModule.Foundation, BeaconModule.Mast, BeaconModule.SignalHead];
        foreach (var order in orders)
        {
            PrototypeProgress state = default;
            for (var i = 0; i < order.Length; i++)
            {
                var mined = Mine(state, order[i]);
                Equal(1, mined.Stone, $"award from {order[i]}");
                state = Build(mined, modules[i]);
                Equal(0, state.Stone, $"price of {modules[i]}");
            }

            Checkpoint(state, AllDeposits, 0, 3, null, false);
            Equal(ActionResult.Applied, state.Activate(out var online), "activate after interleaved mining and building");
            Checkpoint(online, AllDeposits, 0, 3, null, true);
        }
    }

    private static void RejectedActionsPreserveProgress()
    {
        PrototypeProgress start = default;
        Rejected(start, ActionResult.InvalidTarget, start.Mine((Deposit)127, out var invalidDeposit), invalidDeposit);
        Rejected(start, ActionResult.InvalidTarget, start.Build((BeaconModule)127, out var invalidModule), invalidModule);
        Rejected(start, ActionResult.InsufficientStone, start.Build(BeaconModule.Foundation, out var unaffordable), unaffordable);
        Rejected(start, ActionResult.BeaconIncomplete, start.Activate(out var earlySignal), earlySignal);

        var west = Mine(start, Deposit.West);
        Rejected(west, ActionResult.AlreadyMined, west.Mine(Deposit.West, out var duplicate), duplicate);
        Rejected(west, ActionResult.OutOfOrder, west.Build(BeaconModule.Mast, out var outOfOrder), outOfOrder);
        var foundation = Build(west, BeaconModule.Foundation);
        Rejected(foundation, ActionResult.BeaconIncomplete, foundation.Activate(out var partialSignal), partialSignal);
        Rejected(foundation, ActionResult.InsufficientStone, foundation.Build(BeaconModule.Mast, out var missingStone), missingStone);

        var online = RunRoute()[^1];
        Rejected(online, ActionResult.AlreadyOnline, online.Activate(out var repeated), repeated);
    }

    private static void CapturedProgressSurvivesLaterActions()
    {
        var captured = Mine(default, Deposit.Seam);
        var live = Build(Mine(captured, Deposit.East), BeaconModule.Foundation);
        Checkpoint(captured, DepositMask.Seam, 1, 0, BeaconModule.Foundation, false);
        Checkpoint(live, DepositMask.Seam | DepositMask.East, 1, 1, BeaconModule.Mast, false);
    }

    private static PrototypeProgress Mine(PrototypeProgress state, Deposit deposit)
    {
        Equal(ActionResult.Applied, state.Mine(deposit, out var next), $"mine {deposit}");
        return next;
    }

    private static PrototypeProgress Build(PrototypeProgress state, BeaconModule module)
    {
        Equal(ActionResult.Applied, state.Build(module, out var next), $"build {module}");
        return next;
    }

    private static void Rejected(PrototypeProgress before, ActionResult expected, ActionResult actual, PrototypeProgress after)
    {
        Equal(expected, actual, "rejected action result");
        Equal(before, after, $"progress after {expected}");
    }

    private static void Checkpoint(PrototypeProgress state, DepositMask deposits, int stone, int installed,
        BeaconModule? next, bool online)
    {
        Equal(deposits, state.MinedDeposits, "mined deposits");
        Equal(stone, state.Stone, "stone");
        Equal(installed, state.InstalledModules, "installed modules");
        Equal(next, state.NextModule, "next module");
        Equal(online, state.BeaconOnline, "beacon online");
    }

    private static void Equal<T>(T expected, T actual, string context)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{context}: expected {expected}, found {actual}.");
    }
}
