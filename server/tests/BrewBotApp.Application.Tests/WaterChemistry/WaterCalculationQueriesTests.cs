using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.Application.WaterChemistry.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.Tests.WaterChemistry;

public sealed class WaterCalculationQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid profileId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid styleId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid planId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid revisionId = Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd1");
    private static readonly Guid equipmentId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1");
    private static readonly Guid canonicalGypsum = Guid.Parse(
        "10000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid canonicalCaCl2 = Guid.Parse(
        "10000000-0000-0000-0000-000000000002"
    );

    private static readonly DateTimeOffset fixedNow = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var calcRepo = new CalcRepoFake();
        var profileRepo = new ProfileRepoFake();
        var styleRepo = new StyleRepoFake();
        var volCalc = new BrewVolumeAndEquipmentCalculator();
        var waterCalc = new WaterChemistryCalculator();
        var access = new QueryAccessService(new Actor(ownerA));
        var time = new FixedTimeProvider(fixedNow);

        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                null!,
                profileRepo,
                styleRepo,
                volCalc,
                waterCalc,
                access,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                calcRepo,
                null!,
                styleRepo,
                volCalc,
                waterCalc,
                access,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                calcRepo,
                profileRepo,
                null!,
                volCalc,
                waterCalc,
                access,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                calcRepo,
                profileRepo,
                styleRepo,
                null!,
                waterCalc,
                access,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                calcRepo,
                profileRepo,
                styleRepo,
                volCalc,
                null!,
                access,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                calcRepo,
                profileRepo,
                styleRepo,
                volCalc,
                waterCalc,
                null!,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new WaterCalculationQueries(
                calcRepo,
                profileRepo,
                styleRepo,
                volCalc,
                waterCalc,
                access,
                null!
            )
        );
    }

    [Fact]
    public async Task Cancellation_and_unauthenticated_actor_are_enforced_across_all_methods()
    {
        var sut = CreateSut(actorId: Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CalculateWaterVolumesAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CompareWaterWithStyleAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CalculateSaltAdditionsAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.PredictMashPhAsync(null!, cts.Token)
        );

        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.CalculateWaterVolumesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.CompareWaterWithStyleAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.CalculateSaltAdditionsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.PredictMashPhAsync(null!)).Error
        );
    }

    [Fact]
    public async Task CalculateWaterVolumesAsync_works_without_water_chemistry_and_resolves_plan_and_equipment()
    {
        var calcRepo = new CalcRepoFake
        {
            PlanVolumeContext = new WaterPlanVolumeContext(
                planId,
                revisionId,
                TargetVolumeMl: 20000m,
                TargetVolumeBasis: "IntoFermenter",
                EquipmentSnapshots:
                [
                    new WaterPlanEquipmentVolumeSnapshot(
                        equipmentId,
                        "Kettle",
                        CapacityMl: 35000m,
                        WorkingMinMl: 10000m,
                        WorkingMaxMl: 32000m,
                        FermentationMaxMl: 28000m,
                        BoilOffMlPerHour: 3000m
                    ),
                ],
                BoilDuration: TimeSpan.FromMinutes(60),
                Grains:
                [
                    new WaterPlanGrainRow(
                        Guid.NewGuid(),
                        "Pilsner Malt",
                        4500m,
                        "g",
                        "Malt",
                        "Mash"
                    ),
                    new WaterPlanGrainRow(
                        Guid.NewGuid(),
                        "Flaked Oats",
                        500m,
                        "g",
                        "Adjunct",
                        "Mash"
                    ),
                    new WaterPlanGrainRow(
                        Guid.NewGuid(),
                        "Malt Extract Pack",
                        1m,
                        "each",
                        "Malt",
                        "Boil"
                    ),
                ]
            ),
        };
        var sut = CreateSut(calcRepo: calcRepo);

        var result = await sut.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(
                BrewPlanId: planId,
                WaterToGrainRatioMlPerG: 3.0m,
                MaltAbsorptionMlPerG: 1.0m,
                MashTunDeadspaceMl: 0m,
                HopAbsorptionMl: 0m,
                KettleTrubLossMl: 0m,
                FermenterTrubLossMl: 0m,
                ThermalShrinkagePercent: 4m
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var data = result.Value!;
        Assert.Equal(planId, data.BrewPlanId);
        Assert.Equal(revisionId, data.PlanRevisionId);
        Assert.Equal(VolumeCheckpoint.IntoFermenter, data.ResolvedTargetCheckpoint);
        Assert.Equal(20000m, data.ResolvedTargetVolumeMl);
        Assert.Equal(5000m, data.ResolvedGrainMassG);
        Assert.Equal(["Malt Extract Pack"], data.SkippedNonMassGrainNames);
        Assert.Equal(CalculationStatus.Success, data.Calculation.Status);
        Assert.NotNull(data.Calculation.Data);
        Assert.Equal(15000m, data.Calculation.Data.MashWaterMl.Value);
        Assert.True(data.Calculation.Data.SpargeWaterMl.Value > 0m);
        Assert.True(data.Calculation.Data.TotalWaterMl.Value > 15000m);
    }

    [Fact]
    public async Task CalculateWaterVolumesAsync_returns_NotFound_or_Unavailable_when_inputs_missing()
    {
        var calcRepo = new CalcRepoFake
        {
            EquipmentVolumeContext = new WaterEquipmentVolumeContext(
                equipmentId,
                "Kettle",
                CapacityMl: 30000m,
                WorkingMinMl: 10000m,
                WorkingRecommendedMl: 5000m, // inconsistent with WorkingMinMl; should be sanitized cleanly
                WorkingMaxMl: 28000m,
                FermentationMaxMl: null,
                BoilOffMlPerHour: 2500m
            ),
        };
        var sut = CreateSut(calcRepo: calcRepo);

        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "BrewPlan"),
            (
                await sut.CalculateWaterVolumesAsync(
                    new WaterVolumeCalculationQuery(BrewPlanId: planId)
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "EquipmentId"),
            (
                await sut.CalculateWaterVolumesAsync(
                    new WaterVolumeCalculationQuery(EquipmentId: Guid.Empty)
                )
            ).Error
        );

        var missingTarget = await sut.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(EquipmentId: equipmentId, GrainMassG: 4000m)
        );
        Assert.True(missingTarget.IsSuccess);
        Assert.Equal(equipmentId, missingTarget.Value!.EquipmentId);
        Assert.Equal(CalculationStatus.Unavailable, missingTarget.Value.Calculation.Status);
        Assert.Null(missingTarget.Value.Calculation.Data);
        Assert.NotEmpty(missingTarget.Value.Calculation.MissingInputs);

        var missingTargetWithPlan = await CreateSut(
                calcRepo: new CalcRepoFake
                {
                    PlanVolumeContext = new WaterPlanVolumeContext(
                        planId,
                        revisionId,
                        TargetVolumeMl: null,
                        TargetVolumeBasis: null,
                        EquipmentSnapshots:
                        [
                            new WaterPlanEquipmentVolumeSnapshot(
                                equipmentId,
                                "Boil",
                                35000m,
                                10000m,
                                32000m,
                                null,
                                3000m
                            ),
                        ],
                        BoilDuration: TimeSpan.FromMinutes(60),
                        Grains: []
                    ),
                }
            )
            .CalculateWaterVolumesAsync(new WaterVolumeCalculationQuery(BrewPlanId: planId));
        Assert.True(missingTargetWithPlan.IsSuccess);
        Assert.Equal(equipmentId, missingTargetWithPlan.Value!.EquipmentId);
        Assert.Equal(CalculationStatus.Unavailable, missingTargetWithPlan.Value.Calculation.Status);

        var validWithSanitizedEquipment = await sut.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(
                EquipmentId: equipmentId,
                TargetVolumeMl: 20000m,
                GrainMassG: 4000m,
                WaterToGrainRatioMlPerG: 3.0m,
                MaltAbsorptionMlPerG: 1.0m,
                BoilDuration: TimeSpan.FromMinutes(60),
                MashTunDeadspaceMl: 0m,
                HopAbsorptionMl: 0m,
                KettleTrubLossMl: 0m,
                FermenterTrubLossMl: 0m,
                ThermalShrinkagePercent: 4m
            )
        );
        Assert.True(validWithSanitizedEquipment.IsSuccess);
        Assert.Equal(
            CalculationStatus.Success,
            validWithSanitizedEquipment.Value!.Calculation.Status
        );
    }

    [Fact]
    public async Task CompareWaterWithStyleAsync_validates_sources_and_evaluates_raw_and_treated_water()
    {
        var profileRepo = new ProfileRepoFake { DetailResult = CreateRoProfileDetails() };
        var styleRepo = new StyleRepoFake { StyleResult = CreateIpaStyleDetails() };
        var sut = CreateSut(profileRepo: profileRepo, styleRepo: styleRepo);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "SourceProfile"),
            (
                await sut.CompareWaterWithStyleAsync(
                    new WaterStyleComparisonQuery(
                        WaterProfileId: profileId,
                        SourceProfile: new WaterProfile(CaPpm: 10m),
                        BeerStyleId: styleId
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BeerStyleId"),
            (
                await sut.CompareWaterWithStyleAsync(
                    new WaterStyleComparisonQuery(WaterProfileId: profileId)
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TargetRanges"),
            (
                await sut.CompareWaterWithStyleAsync(
                    new WaterStyleComparisonQuery(
                        WaterProfileId: profileId,
                        BeerStyleId: styleId,
                        TargetRanges: new TargetWaterProfileRanges(CaPpm: new IonRange(50m, 150m))
                    )
                )
            ).Error
        );

        var rawEval = await sut.CompareWaterWithStyleAsync(
            new WaterStyleComparisonQuery(WaterProfileId: profileId, BeerStyleId: styleId)
        );
        Assert.True(rawEval.IsSuccess, $"Unexpected error: {rawEval.Error}");
        Assert.Null(rawEval.Value!.TreatmentPreview);
        Assert.Equal("21A", rawEval.Value.BeerStyleCode);
        Assert.False(rawEval.Value.Evaluation.Data!.AllTargetedIonsInRange);

        var treatedEval = await sut.CompareWaterWithStyleAsync(
            new WaterStyleComparisonQuery(
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                WaterVolumeMl: 20000m,
                SaltAdditions:
                [
                    new SaltAdditionInput(SaltType.Gypsum, 6.0m),
                    new SaltAdditionInput(SaltType.CalciumChlorideDihydrate, 2.5m),
                    new SaltAdditionInput(SaltType.EpsomSalt, 2.0m),
                ]
            )
        );
        Assert.True(treatedEval.IsSuccess, $"Unexpected error: {treatedEval.Error}");
        Assert.NotNull(treatedEval.Value!.TreatmentPreview);
        Assert.Equal(CalculationStatus.Success, treatedEval.Value.TreatmentPreview!.Status);
        Assert.True(treatedEval.Value.Evaluation.Data!.AllTargetedIonsInRange);
        Assert.Equal(
            ChlorideSulfateBalanceStatus.MatchesPreference,
            treatedEval.Value.Evaluation.Data.BalanceStatus
        );
    }

    [Fact]
    public async Task CalculateSaltAdditionsAsync_respects_inventory_reservations_ambiguity_and_expiry()
    {
        var gypsumPkg = Guid.Parse("20000000-0000-0000-0000-000000000001");
        var cacl2AmbiguousPkg = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var cacl2DihydratePkg = Guid.Parse("20000000-0000-0000-0000-000000000003");
        var expiredEpsomPkg = Guid.Parse("20000000-0000-0000-0000-000000000004");
        var nonGramAcidPkg = Guid.Parse("20000000-0000-0000-0000-000000000005");
        var otherPlanId = Guid.Parse("30000000-0000-0000-0000-000000000001");

        var calcRepo = new CalcRepoFake
        {
            SaltPackages =
            [
                new WaterSaltInventoryPackageRecord(
                    gypsumPkg,
                    canonicalGypsum,
                    "Gypsum",
                    "Brewing Gypsum",
                    "WaterAddition",
                    CurrentAmount: 10m,
                    InitialUnit: "g",
                    Form: "Powder",
                    ConcentrationPercent: null,
                    ConcentrationBasis: null,
                    BestBefore: DateOnly.FromDateTime(fixedNow.UtcDateTime).AddDays(90)
                ),
                new WaterSaltInventoryPackageRecord(
                    cacl2AmbiguousPkg,
                    canonicalCaCl2,
                    "Calcium Chloride",
                    "CaCl2 Flakes",
                    "WaterAddition",
                    CurrentAmount: 50m,
                    InitialUnit: "g",
                    Form: "Flakes",
                    ConcentrationPercent: null,
                    ConcentrationBasis: null,
                    BestBefore: null
                ),
                new WaterSaltInventoryPackageRecord(
                    cacl2DihydratePkg,
                    null,
                    null,
                    "CaCl2 77%",
                    "WaterAddition",
                    CurrentAmount: 40m,
                    InitialUnit: "g",
                    Form: "Dihydrate",
                    ConcentrationPercent: 77m,
                    ConcentrationBasis: "MassFraction",
                    BestBefore: null
                ),
                new WaterSaltInventoryPackageRecord(
                    expiredEpsomPkg,
                    null,
                    null,
                    "Epsom Salt MgSO4",
                    "WaterAddition",
                    CurrentAmount: 100m,
                    InitialUnit: "g",
                    Form: null,
                    ConcentrationPercent: null,
                    ConcentrationBasis: null,
                    BestBefore: DateOnly.FromDateTime(fixedNow.UtcDateTime).AddDays(-1)
                ),
                new WaterSaltInventoryPackageRecord(
                    nonGramAcidPkg,
                    null,
                    null,
                    "Lactic Acid 80%",
                    "WaterAddition",
                    CurrentAmount: 500m,
                    InitialUnit: "ml",
                    Form: "Liquid",
                    ConcentrationPercent: 80m,
                    ConcentrationBasis: "MassFraction",
                    BestBefore: null
                ),
            ],
            SaltReservations =
            [
                // 4g package-bound reservation on Gypsum for another plan -> leaves 6g free
                new WaterSaltInventoryReservationRecord(
                    otherPlanId,
                    gypsumPkg,
                    canonicalGypsum,
                    4m
                ),
                // 3g canonical-bound reservation on Gypsum for THIS plan -> excluded when ExcludeBrewPlanId == planId
                new WaterSaltInventoryReservationRecord(planId, null, canonicalGypsum, 3m),
            ],
        };

        var profileRepo = new ProfileRepoFake { DetailResult = CreateRoProfileDetails() };
        var styleRepo = new StyleRepoFake { StyleResult = CreateIpaStyleDetails() };
        var sut = CreateSut(calcRepo: calcRepo, profileRepo: profileRepo, styleRepo: styleRepo);

        var result = await sut.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                UseInventoryStock: true,
                IncludeExpiredStock: false,
                ExcludeBrewPlanId: planId
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var data = result.Value!;
        Assert.True(data.InventoryStockApplied);

        var gypsumAvail = Assert.Single(
            data.InventoryAvailability,
            a => a.SaltType == SaltType.Gypsum
        );
        Assert.Equal(10m, gypsumAvail.TotalOnHandG);
        Assert.Equal(4m, gypsumAvail.ReservedG);
        Assert.Equal(6m, gypsumAvail.FreeAvailableG);

        Assert.Contains(
            data.InventoryIssues,
            i => i.InventoryItemId == cacl2AmbiguousPkg && i.Code == "AmbiguousSaltForm"
        );
        Assert.Contains(
            data.InventoryIssues,
            i => i.InventoryItemId == expiredEpsomPkg && i.Code == "ExpiredPackage"
        );
        Assert.DoesNotContain(data.InventoryAvailability, a => a.SaltType == SaltType.EpsomSalt);

        var gypsumDose = data.Calculation.Data!.RecommendedDoses.FirstOrDefault(d =>
            d.SaltType == SaltType.Gypsum
        );
        if (gypsumDose is not null)
        {
            Assert.True(gypsumDose.MassG <= 6m);
        }
    }

    [Fact]
    public async Task CalculateSaltAdditionsAsync_rejects_dual_id_binding_does_not_misclassify_mel_substring_and_preserves_Known_status_when_stock_empty()
    {
        var fineSaltPkg = Guid.Parse("20000000-0000-0000-0000-000000000010");
        var calcRepo = new CalcRepoFake
        {
            SaltPackages =
            [
                new WaterSaltInventoryPackageRecord(
                    fineSaltPkg,
                    null,
                    null,
                    "Мелкая соль йодированная",
                    "WaterAddition",
                    CurrentAmount: 100m,
                    InitialUnit: "g",
                    Form: null,
                    ConcentrationPercent: null,
                    ConcentrationBasis: null,
                    BestBefore: null
                ),
            ],
        };
        var profileRepo = new ProfileRepoFake { DetailResult = CreateRoProfileDetails() };
        var styleRepo = new StyleRepoFake { StyleResult = CreateIpaStyleDetails() };
        var sut = CreateSut(calcRepo: calcRepo, profileRepo: profileRepo, styleRepo: styleRepo);

        var dualBindingError = await sut.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                InventorySaltBindings:
                [
                    new WaterSaltInventoryBinding(
                        SaltType.Gypsum,
                        CanonicalIngredientId: canonicalGypsum,
                        InventoryItemId: fineSaltPkg
                    ),
                ]
            )
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "InventorySaltBindings"),
            dualBindingError.Error
        );

        var emptyStock = await sut.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                UseInventoryStock: true
            )
        );
        Assert.True(emptyStock.IsSuccess);
        Assert.Empty(emptyStock.Value!.InventoryAvailability);
        Assert.Equal(CalculationStatus.Unavailable, emptyStock.Value.Calculation.Status);
        Assert.Equal(WaterSourceStatus.Known, emptyStock.Value.Calculation.Data!.SourceStatus);
        Assert.Contains(
            emptyStock.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.SaltInventoryLimitReached
        );

        var invalidVolWithEmptyStock = await sut.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 0m,
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                UseInventoryStock: true
            )
        );
        Assert.True(invalidVolWithEmptyStock.IsSuccess);
        Assert.Equal(
            CalculationStatus.InvalidInput,
            invalidVolWithEmptyStock.Value!.Calculation.Status
        );
        Assert.Contains(
            invalidVolWithEmptyStock.Value.Calculation.Errors,
            e => e.Code == DiagnosticCodes.NonPositiveVolume
        );
    }

    [Fact]
    public async Task PredictMashPhAsync_returns_Unavailable_for_empty_grains_and_surfaces_grain_diagnostics_when_volume_missing()
    {
        var sut = CreateSut();

        var emptyGrains = await sut.PredictMashPhAsync(
            new MashPhPredictionQuery(
                SourceProfile: new WaterProfile(50m, 5m, 10m, 60m, 70m, 40m, 7.3m),
                MashVolumeMl: 15000m,
                Grains: []
            )
        );
        Assert.True(emptyGrains.IsSuccess);
        Assert.Equal(CalculationStatus.Unavailable, emptyGrains.Value!.Calculation.Status);
        Assert.Contains(
            emptyGrains.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingGrainDistilledWaterPh
        );

        var nonGramPlanOnly = await CreateSut(
                calcRepo: new CalcRepoFake
                {
                    PlanMashPhContext = new WaterPlanMashPhContext(
                        planId,
                        revisionId,
                        MashVolumeMl: null,
                        MashSourceName: "Tap",
                        MashSourceCaPpm: 50m,
                        MashSourceMgPpm: 5m,
                        MashSourceNaPpm: 10m,
                        MashSourceClPpm: 60m,
                        MashSourceSo4Ppm: 70m,
                        MashSourceHco3Ppm: 40m,
                        MashSourcePh: 7.3m,
                        Malts:
                        [
                            new WaterPlanGrainRow(
                                Guid.NewGuid(),
                                "Extract Can",
                                1m,
                                "each",
                                "Malt",
                                "Boil"
                            ),
                        ]
                    ),
                }
            )
            .PredictMashPhAsync(new MashPhPredictionQuery(BrewPlanId: planId));
        Assert.True(nonGramPlanOnly.IsSuccess);
        Assert.Equal(CalculationStatus.Unavailable, nonGramPlanOnly.Value!.Calculation.Status);
        Assert.Contains(
            nonGramPlanOnly.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingWaterVolume
        );
        var grainDiag = Assert.Single(
            nonGramPlanOnly.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingGrainDistilledWaterPh
        );
        Assert.Contains("Extract Can", grainDiag.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CalculateWaterVolumesAsync_does_not_leak_fermenter_limits_or_boiloff_into_kettle_or_mash()
    {
        var standaloneFermenter = await CreateSut(
                calcRepo: new CalcRepoFake
                {
                    EquipmentVolumeContext = new WaterEquipmentVolumeContext(
                        equipmentId,
                        "Fermenter",
                        CapacityMl: 25000m,
                        WorkingMinMl: 10000m,
                        WorkingRecommendedMl: 20000m,
                        WorkingMaxMl: 22000m,
                        FermentationMaxMl: 22000m,
                        BoilOffMlPerHour: 3500m
                    ),
                }
            )
            .CalculateWaterVolumesAsync(
                new WaterVolumeCalculationQuery(
                    EquipmentId: equipmentId,
                    TargetVolumeMl: 20000m,
                    GrainMassG: 5000m,
                    WaterToGrainRatioMlPerG: 3.0m,
                    MaltAbsorptionMlPerG: 1.0m,
                    BoilDuration: TimeSpan.FromMinutes(60),
                    BoilOffMlPerHour: 2500m,
                    MashTunDeadspaceMl: 0m,
                    HopAbsorptionMl: 0m,
                    KettleTrubLossMl: 0m,
                    FermenterTrubLossMl: 0m,
                    ThermalShrinkagePercent: 4m
                )
            );
        Assert.True(standaloneFermenter.IsSuccess);
        Assert.Equal(CalculationStatus.Success, standaloneFermenter.Value!.Calculation.Status);
        Assert.DoesNotContain(
            standaloneFermenter.Value.Calculation.Warnings,
            w =>
                w.Code == DiagnosticCodes.KettleCapacityExceeded
                || w.Code == DiagnosticCodes.MashTunCapacityExceeded
        );

        var standaloneFermenterMissingBoilOff = await CreateSut(
                calcRepo: new CalcRepoFake
                {
                    EquipmentVolumeContext = new WaterEquipmentVolumeContext(
                        equipmentId,
                        "Fermenter",
                        CapacityMl: 25000m,
                        WorkingMinMl: 10000m,
                        WorkingRecommendedMl: 20000m,
                        WorkingMaxMl: 22000m,
                        FermentationMaxMl: 22000m,
                        BoilOffMlPerHour: 3500m
                    ),
                }
            )
            .CalculateWaterVolumesAsync(
                new WaterVolumeCalculationQuery(
                    EquipmentId: equipmentId,
                    TargetVolumeMl: 20000m,
                    GrainMassG: 5000m,
                    WaterToGrainRatioMlPerG: 3.0m,
                    MaltAbsorptionMlPerG: 1.0m,
                    BoilDuration: TimeSpan.FromMinutes(60),
                    MashTunDeadspaceMl: 0m,
                    HopAbsorptionMl: 0m,
                    KettleTrubLossMl: 0m,
                    FermenterTrubLossMl: 0m,
                    ThermalShrinkagePercent: 4m
                )
            );
        Assert.True(standaloneFermenterMissingBoilOff.IsSuccess);
        Assert.Null(standaloneFermenterMissingBoilOff.Value!.Calculation.Data!.BoilOffMl.Value);

        var planWithFermenterOnly = await CreateSut(
                calcRepo: new CalcRepoFake
                {
                    PlanVolumeContext = new WaterPlanVolumeContext(
                        planId,
                        revisionId,
                        TargetVolumeMl: 20000m,
                        TargetVolumeBasis: "IntoFermenter",
                        EquipmentSnapshots:
                        [
                            new WaterPlanEquipmentVolumeSnapshot(
                                equipmentId,
                                "Fermenter",
                                CapacityMl: 25000m,
                                WorkingMinMl: 10000m,
                                WorkingMaxMl: 22000m,
                                FermentationMaxMl: 22000m,
                                BoilOffMlPerHour: 3000m
                            ),
                        ],
                        BoilDuration: TimeSpan.FromMinutes(60),
                        Grains:
                        [
                            new WaterPlanGrainRow(
                                Guid.NewGuid(),
                                "Pilsner Malt",
                                5000m,
                                "g",
                                "Malt",
                                "Mash"
                            ),
                        ]
                    ),
                }
            )
            .CalculateWaterVolumesAsync(
                new WaterVolumeCalculationQuery(
                    BrewPlanId: planId,
                    WaterToGrainRatioMlPerG: 3.0m,
                    MaltAbsorptionMlPerG: 1.0m,
                    MashTunDeadspaceMl: 0m,
                    HopAbsorptionMl: 0m,
                    KettleTrubLossMl: 0m,
                    FermenterTrubLossMl: 0m,
                    ThermalShrinkagePercent: 4m
                )
            );
        Assert.True(planWithFermenterOnly.IsSuccess);
        Assert.Null(planWithFermenterOnly.Value!.Calculation.Data!.BoilOffMl.Value);
        Assert.DoesNotContain(
            planWithFermenterOnly.Value.Calculation.Warnings,
            w =>
                w.Code == DiagnosticCodes.KettleCapacityExceeded
                || w.Code == DiagnosticCodes.MashTunCapacityExceeded
        );

        var fermenterWithKettlePlan = await CreateSut(
                calcRepo: new CalcRepoFake
                {
                    EquipmentVolumeContext = new WaterEquipmentVolumeContext(
                        equipmentId,
                        "Fermenter",
                        CapacityMl: 25000m,
                        WorkingMinMl: 10000m,
                        WorkingRecommendedMl: 20000m,
                        WorkingMaxMl: 22000m,
                        FermentationMaxMl: 22000m,
                        BoilOffMlPerHour: 4500m
                    ),
                    PlanVolumeContext = new WaterPlanVolumeContext(
                        planId,
                        revisionId,
                        TargetVolumeMl: 20000m,
                        TargetVolumeBasis: "IntoFermenter",
                        EquipmentSnapshots:
                        [
                            new WaterPlanEquipmentVolumeSnapshot(
                                Guid.NewGuid(),
                                "Kettle",
                                CapacityMl: 40000m,
                                WorkingMinMl: 10000m,
                                WorkingMaxMl: 35000m,
                                FermentationMaxMl: null,
                                BoilOffMlPerHour: 2800m
                            ),
                        ],
                        BoilDuration: TimeSpan.FromMinutes(60),
                        Grains:
                        [
                            new WaterPlanGrainRow(
                                Guid.NewGuid(),
                                "Pilsner Malt",
                                5000m,
                                "g",
                                "Malt",
                                "Mash"
                            ),
                        ]
                    ),
                }
            )
            .CalculateWaterVolumesAsync(
                new WaterVolumeCalculationQuery(
                    BrewPlanId: planId,
                    EquipmentId: equipmentId,
                    WaterToGrainRatioMlPerG: 3.0m,
                    MaltAbsorptionMlPerG: 1.0m,
                    MashTunDeadspaceMl: 0m,
                    HopAbsorptionMl: 0m,
                    KettleTrubLossMl: 0m,
                    FermenterTrubLossMl: 0m,
                    ThermalShrinkagePercent: 4m
                )
            );
        Assert.True(fermenterWithKettlePlan.IsSuccess);
        Assert.Equal(2800m, fermenterWithKettlePlan.Value!.Calculation.Data!.BoilOffMl.Value);
        Assert.DoesNotContain(
            fermenterWithKettlePlan.Value.Calculation.Warnings,
            w =>
                w.Code == DiagnosticCodes.KettleCapacityExceeded
                || w.Code == DiagnosticCodes.MashTunCapacityExceeded
        );
    }

    [Fact]
    public async Task PredictMashPhAsync_evaluates_direct_inputs_and_reports_missing_plan_grain_properties()
    {
        var calcRepo = new CalcRepoFake
        {
            PlanMashPhContext = new WaterPlanMashPhContext(
                planId,
                revisionId,
                MashVolumeMl: 15000m,
                MashSourceName: "Saved Mash Water",
                MashSourceCaPpm: 50m,
                MashSourceMgPpm: 5m,
                MashSourceNaPpm: 10m,
                MashSourceClPpm: 60m,
                MashSourceSo4Ppm: 70m,
                MashSourceHco3Ppm: 40m,
                MashSourcePh: 7.3m,
                Malts:
                [
                    new WaterPlanGrainRow(
                        Guid.NewGuid(),
                        "Pilsner Malt",
                        4500m,
                        "g",
                        "Malt",
                        "Mash"
                    ),
                ]
            ),
        };
        var sut = CreateSut(calcRepo: calcRepo);

        var direct = await sut.PredictMashPhAsync(
            new MashPhPredictionQuery(
                SourceProfile: new WaterProfile(50m, 5m, 10m, 60m, 70m, 40m, 7.3m),
                MashVolumeMl: 15000m,
                Grains: [new MashGrainPhInput("g1", "Pilsner", 4500m, DistilledWaterPh: 5.75m)],
                DefaultBufferingCapacityMeqPerKgPerPh: 45m
            )
        );
        Assert.True(direct.IsSuccess, $"Unexpected error: {direct.Error}");
        Assert.Equal(CalculationStatus.Success, direct.Value!.Calculation.Status);
        Assert.Equal(
            MetricStatus.Calculated,
            direct.Value.Calculation.Data!.PredictedMashPhRoomTemp.Status
        );

        var planMissingGrainDiPh = await sut.PredictMashPhAsync(
            new MashPhPredictionQuery(BrewPlanId: planId)
        );
        Assert.True(planMissingGrainDiPh.IsSuccess);
        Assert.Equal(planId, planMissingGrainDiPh.Value!.BrewPlanId);
        Assert.Equal(15000m, planMissingGrainDiPh.Value.ResolvedMashVolumeMl);
        Assert.Equal(CalculationStatus.Unavailable, planMissingGrainDiPh.Value.Calculation.Status);
        Assert.Contains(
            planMissingGrainDiPh.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingGrainDistilledWaterPh
        );
    }

    private static WaterCalculationQueries CreateSut(
        CalcRepoFake? calcRepo = null,
        ProfileRepoFake? profileRepo = null,
        StyleRepoFake? styleRepo = null,
        Guid? actorId = null
    ) =>
        new(
            calcRepo ?? new CalcRepoFake(),
            profileRepo ?? new ProfileRepoFake(),
            styleRepo ?? new StyleRepoFake(),
            new BrewVolumeAndEquipmentCalculator(),
            new WaterChemistryCalculator(),
            new QueryAccessService(new Actor(actorId ?? ownerA)),
            new FixedTimeProvider(fixedNow)
        );

    private static WaterProfileDetails CreateRoProfileDetails()
    {
        var eval = WaterProfileChemistryEvaluator.Evaluate(0m, 0m, 0m, 0m, 0m, 0m, 7.0m);
        return new WaterProfileDetails(
            profileId,
            "RO Water",
            0m,
            0m,
            0m,
            0m,
            0m,
            0m,
            7.0m,
            eval.ChemistryStatus,
            eval.KnownIons,
            eval.UnknownIons,
            eval.IsPhKnown,
            null,
            null,
            fixedNow,
            fixedNow,
            1L,
            null
        );
    }

    private static BeerStyleDetails CreateIpaStyleDetails() =>
        new(
            styleId,
            "BJCP",
            "2021",
            "2021-v1",
            "21A",
            "American IPA",
            null,
            new BeerStyleRange(14.0m, 17.5m),
            new BeerStyleRange(2.5m, 4.0m),
            new BeerStyleRange(5.5m, 7.5m),
            new BeerStyleRange(40m, 70m),
            new BeerStyleRange(11.8m, 27.6m),
            new BeerStyleWaterTargets(
                new BeerStyleRange(50m, 150m),
                new BeerStyleRange(0m, 30m),
                new BeerStyleRange(0m, 50m),
                new BeerStyleRange(20m, 75m),
                new BeerStyleRange(100m, 250m),
                new BeerStyleRange(0m, 50m),
                "Hop"
            ),
            null,
            true,
            fixedNow
        );

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class CalcRepoFake : IWaterCalculationReadRepository
    {
        public WaterPlanVolumeContext? PlanVolumeContext { get; init; }
        public WaterEquipmentVolumeContext? EquipmentVolumeContext { get; init; }
        public WaterPlanMashPhContext? PlanMashPhContext { get; init; }
        public IReadOnlyList<WaterSaltInventoryPackageRecord> SaltPackages { get; init; } = [];
        public IReadOnlyList<WaterSaltInventoryReservationRecord> SaltReservations { get; init; } =
        [];

        public Task<WaterPlanVolumeContext?> GetPlanWaterVolumeContextAsync(
            Guid ownerId,
            Guid brewPlanId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.PlanVolumeContext);

        public Task<WaterEquipmentVolumeContext?> GetEquipmentVolumeContextAsync(
            Guid ownerId,
            Guid equipmentId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.EquipmentVolumeContext);

        public Task<WaterPlanMashPhContext?> GetPlanMashPhContextAsync(
            Guid ownerId,
            Guid brewPlanId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.PlanMashPhContext);

        public Task<
            IReadOnlyList<WaterSaltInventoryPackageRecord>
        > ListWaterSaltInventoryPackagesAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid>? explicitPackageIds,
            IReadOnlyCollection<Guid>? explicitCanonicalIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.SaltPackages);

        public Task<
            IReadOnlyList<WaterSaltInventoryReservationRecord>
        > ListActiveSaltReservationsAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid> canonicalIds,
            IReadOnlyCollection<Guid> packageIds,
            Guid? excludeBrewPlanId,
            CancellationToken cancellationToken = default
        )
        {
            var filtered = this
                .SaltReservations.Where(r =>
                    !excludeBrewPlanId.HasValue || r.BrewPlanId != excludeBrewPlanId.Value
                )
                .ToList();
            return Task.FromResult<IReadOnlyList<WaterSaltInventoryReservationRecord>>(filtered);
        }
    }

    private sealed class ProfileRepoFake : IWaterProfileReadRepository
    {
        public WaterProfileDetails? DetailResult { get; init; }

        public Task<WaterProfilePage> ListProfilesAsync(
            Guid ownerId,
            WaterProfileListQuery query,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new WaterProfilePage(query, [], 0, false));

        public Task<WaterProfileDetails?> GetProfileDetailsAsync(
            Guid ownerId,
            Guid waterProfileId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.DetailResult);
    }

    private sealed class StyleRepoFake : IBeerStyleReadRepository
    {
        public BeerStyleDetails? StyleResult { get; init; }

        public Task<BeerStylePage> SearchStylesAsync(
            BeerStyleSearchQuery query,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new BeerStylePage(query, [], 0, false));

        public Task<BeerStyleDetails?> GetStyleDetailsAsync(
            Guid beerStyleId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.StyleResult);
    }
}
