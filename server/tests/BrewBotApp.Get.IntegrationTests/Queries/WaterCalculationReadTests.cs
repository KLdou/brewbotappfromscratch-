using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class WaterCalculationReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "water_calculation.volumes")]
    public async Task Owner_volumes_loads_plan_and_equipment_without_mutations_and_enforces_ownership()
    {
        var calcA = this.fixture.WaterCalculationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );

        var equipResult = await calcA.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(
                EquipmentId: ReadFixtureIds.OwnerAEquipmentKettleA,
                TargetCheckpoint: VolumeCheckpoint.IntoFermenter,
                TargetVolumeMl: 20000m,
                GrainMassG: 4500m,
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
        Assert.True(equipResult.IsSuccess, $"Unexpected error: {equipResult.Error}");
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentKettleA, equipResult.Value!.EquipmentId);
        Assert.Equal(CalculationStatus.Success, equipResult.Value.Calculation.Status);
        Assert.Equal(13500m, equipResult.Value.Calculation.Data!.MashWaterMl.Value);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var planResult = await calcA.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(
                BrewPlanId: BrewPlanFixtureIds.Plan2,
                TargetVolumeMl: 20000m,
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
        Assert.True(planResult.IsSuccess, $"Unexpected error: {planResult.Error}");
        Assert.Equal(BrewPlanFixtureIds.Plan2, planResult.Value!.BrewPlanId);
        Assert.Equal(BrewPlanFixtureIds.Revision3, planResult.Value.PlanRevisionId);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var planWithoutManualBoilDuration = await calcA.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(
                BrewPlanId: BrewPlanFixtureIds.Plan2,
                TargetVolumeMl: 20000m
            )
        );
        Assert.True(planWithoutManualBoilDuration.IsSuccess);
        Assert.Equal(
            CalculationStatus.Partial,
            planWithoutManualBoilDuration.Value!.Calculation.Status
        );
        Assert.Contains(
            planWithoutManualBoilDuration.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingBoilDuration
        );
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var foreignPlan = await calcA.CalculateWaterVolumesAsync(
            new WaterVolumeCalculationQuery(BrewPlanId: BrewPlanFixtureIds.Plan8)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewPlan"), foreignPlan.Error);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "water_calculation.style_compare")]
    public async Task Owner_style_compare_reads_profile_and_style_without_mutations()
    {
        var calcB = this.fixture.WaterCalculationQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );

        var againstFixtureStyle = await calcB.CompareWaterWithStyleAsync(
            new WaterStyleComparisonQuery(
                WaterProfileId: BrewPlanResourcesFixtureIds.WaterProfile2,
                BeerStyleId: ReadFixtureIds.BohemianPilsnerStyle
            )
        );
        Assert.True(
            againstFixtureStyle.IsSuccess,
            $"Unexpected error: {againstFixtureStyle.Error}"
        );
        Assert.Equal("3B", againstFixtureStyle.Value!.BeerStyleCode);
        Assert.Equal(CalculationStatus.Unavailable, againstFixtureStyle.Value.Evaluation.Status);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());

        recorderB.Reset();
        var treatedAgainstTargets = await calcB.CompareWaterWithStyleAsync(
            new WaterStyleComparisonQuery(
                WaterProfileId: BrewPlanResourcesFixtureIds.WaterProfile2,
                TargetRanges: new TargetWaterProfileRanges(
                    CaPpm: new IonRange(50m, 150m),
                    ClPpm: new IonRange(20m, 80m),
                    So4Ppm: new IonRange(50m, 200m),
                    ChlorideSulfatePreference: ChlorideSulfatePreference.Hop
                ),
                WaterVolumeMl: 20000m,
                SaltAdditions: [new SaltAdditionInput(SaltType.Gypsum, 4.0m)]
            )
        );
        Assert.True(
            treatedAgainstTargets.IsSuccess,
            $"Unexpected error: {treatedAgainstTargets.Error}"
        );
        Assert.NotNull(treatedAgainstTargets.Value!.TreatmentPreview);
        Assert.Equal(
            CalculationStatus.Success,
            treatedAgainstTargets.Value.TreatmentPreview!.Status
        );
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "water_calculation.salts")]
    public async Task Owner_salt_calculation_executes_with_profile_and_inventory_reads_without_mutations()
    {
        var calcB = this.fixture.WaterCalculationQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );

        var withoutStock = await calcB.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: BrewPlanResourcesFixtureIds.WaterProfile2,
                TargetRanges: new TargetWaterProfileRanges(
                    CaPpm: new IonRange(90m, 150m),
                    So4Ppm: new IonRange(100m, 200m),
                    ChlorideSulfatePreference: ChlorideSulfatePreference.Hop
                ),
                UseInventoryStock: false
            )
        );
        Assert.True(withoutStock.IsSuccess, $"Unexpected error: {withoutStock.Error}");
        Assert.False(withoutStock.Value!.InventoryStockApplied);
        Assert.Equal(CalculationStatus.Success, withoutStock.Value.Calculation.Status);
        Assert.NotEmpty(withoutStock.Value.Calculation.Data!.RecommendedDoses);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());

        recorderB.Reset();
        var withStock = await calcB.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: BrewPlanResourcesFixtureIds.WaterProfile2,
                TargetRanges: new TargetWaterProfileRanges(
                    CaPpm: new IonRange(90m, 150m),
                    So4Ppm: new IonRange(100m, 200m)
                ),
                UseInventoryStock: true
            )
        );
        Assert.True(withStock.IsSuccess, $"Unexpected error: {withStock.Error}");
        Assert.True(withStock.Value!.InventoryStockApplied);
        recorderB.AssertZeroMutations();
        Assert.Empty(contextB.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "water_calculation.mash_ph")]
    public async Task Owner_mash_ph_loads_plan_water_snapshot_and_enforces_ownership()
    {
        var calcA = this.fixture.WaterCalculationQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );

        var planPh = await calcA.PredictMashPhAsync(
            new MashPhPredictionQuery(
                BrewPlanId: BrewPlanFixtureIds.Plan3,
                Grains: [new MashGrainPhInput("g1", "Pilsner", 4500m, DistilledWaterPh: 5.75m)],
                DefaultBufferingCapacityMeqPerKgPerPh: 45m
            )
        );
        Assert.True(planPh.IsSuccess, $"Unexpected error: {planPh.Error}");
        Assert.Equal(BrewPlanFixtureIds.Plan3, planPh.Value!.BrewPlanId);
        Assert.Equal(BrewPlanFixtureIds.Revision5, planPh.Value.PlanRevisionId);
        Assert.Equal(15000m, planPh.Value.ResolvedMashVolumeMl);
        Assert.Equal(CalculationStatus.Success, planPh.Value.Calculation.Status);
        Assert.Equal(
            MetricStatus.Calculated,
            planPh.Value.Calculation.Data!.PredictedMashPhRoomTemp.Status
        );
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var planPhWithoutExplicitGrains = await calcA.PredictMashPhAsync(
            new MashPhPredictionQuery(BrewPlanId: BrewPlanFixtureIds.Plan3)
        );
        Assert.True(planPhWithoutExplicitGrains.IsSuccess);
        Assert.Equal(15000m, planPhWithoutExplicitGrains.Value!.ResolvedMashVolumeMl);
        Assert.Equal(
            CalculationStatus.Unavailable,
            planPhWithoutExplicitGrains.Value.Calculation.Status
        );
        Assert.Contains(
            planPhWithoutExplicitGrains.Value.Calculation.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingGrainDistilledWaterPh
        );
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var foreignPlan = await calcA.PredictMashPhAsync(
            new MashPhPredictionQuery(BrewPlanId: BrewPlanFixtureIds.Plan8)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewPlan"), foreignPlan.Error);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());
    }
}
