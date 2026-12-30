using System;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Recipes;

public sealed class BrewRecipeAndBatchCalculatorTests
{
    private readonly BrewRecipeAndBatchCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateOriginalGravity(null!));
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.RecalculateBatchForGrainBillChange(null!)
        );
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateBitterness(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateColor(null!));
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateFermentationAndAlcohol(null!)
        );
        Assert.Throws<ArgumentNullException>(() => this.calculator.SubstituteHop(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.SubstituteFermentable(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateRecipeSummary(null!));
    }

    // Reference: Metric extract mass balance in °Plato (ASBC / Kunze)
    // 5000 g malt @ 80% AsIs, 75% IntoFermenter efficiency, 20000 ml -> 3000 g extract, 14.183 °P, 1.05762 SG
    [Fact]
    public void CalculateOriginalGravity_AsIsMalt_MatchesMetricReference()
    {
        OriginalGravityRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "pils",
                    "Pilsner Malt",
                    5000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    3.5m,
                    true
                ),
            ],
            EfficiencyPercent: 75.0m,
            EfficiencyBasis: EfficiencyBasis.IntoFermenter,
            EfficiencySource: AssumptionSource.ExplicitInput
        );

        CalculationResult<OriginalGravityData> result = this.calculator.CalculateOriginalGravity(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);

        Assert.Equal(3000.00m, result.Data.TotalExtractG.Value);
        Assert.Equal(14.183m, result.Data.OriginalGravityPlato.Value);
        Assert.Equal(1.05762m, result.Data.OriginalGravitySg.Value);
        Assert.Equal(14.185m, result.Data.OriginalGravityBrix.Value);
        Assert.Equal(EfficiencyBasis.IntoFermenter, result.Data.EfficiencyBasis);
        Assert.Equal(AssumptionSource.ExplicitInput, result.Data.EfficiencySource);
        Assert.Empty(result.Data.ExcludedFermentableIds);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "og_metric_extract" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: DryBasis conversion e_asIs = (E / 100) * (1 - M / 100)
    // 5000 g @ 82% DryBasis, 4% moisture -> 78.72% AsIs -> 2952 g @ 75% efficiency
    [Fact]
    public void CalculateOriginalGravity_DryBasisWithMoisture_AppliesMoistureConversion()
    {
        OriginalGravityRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "pale",
                    "Pale Ale Malt",
                    5000m,
                    82.0m,
                    ExtractBasis.DryBasis,
                    4.0m,
                    5.0m,
                    true
                ),
            ],
            EfficiencyPercent: 75.0m,
            EfficiencyBasis: EfficiencyBasis.IntoFermenter
        );

        CalculationResult<OriginalGravityData> result = this.calculator.CalculateOriginalGravity(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(2952.00m, result.Data.TotalExtractG.Value);
        Assert.Equal(13.968m, result.Data.OriginalGravityPlato.Value);
        Assert.Equal(1.05671m, result.Data.OriginalGravitySg.Value);
    }

    [Fact]
    public void CalculateOriginalGravity_MissingEfficiencyForMashedGrain_ReturnsUnavailableWithoutHiddenDefault()
    {
        OriginalGravityRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "pils",
                    "Pilsner Malt",
                    5000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    3.5m,
                    true
                ),
            ],
            EfficiencyPercent: null
        );

        CalculationResult<OriginalGravityData> result = this.calculator.CalculateOriginalGravity(
            request
        );

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Empty(result.Errors);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingEfficiency);
        Assert.NotNull(result.Data);
        Assert.Null(result.Data.OriginalGravitySg.Value);
        Assert.Equal(AssumptionSource.Unknown, result.Data.EfficiencySource);
    }

    [Fact]
    public void CalculateOriginalGravity_DirectSugarOnlyWithoutEfficiency_Succeeds()
    {
        OriginalGravityRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "dme",
                    "Light DME",
                    3000m,
                    100.0m,
                    ExtractBasis.AsIs,
                    null,
                    6.0m,
                    AffectedByMashEfficiency: false
                ),
            ],
            EfficiencyPercent: null
        );

        CalculationResult<OriginalGravityData> result = this.calculator.CalculateOriginalGravity(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(3000.00m, result.Data.TotalExtractG.Value);
        Assert.Equal(1.05762m, result.Data.OriginalGravitySg.Value);
    }

    [Fact]
    public void CalculateOriginalGravity_OneFermentableMissingExtractOrMoisture_ReturnsPartialWithExcludedId()
    {
        OriginalGravityRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "pils",
                    "Pilsner Malt",
                    4000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    3.5m,
                    true
                ),
                new FermentableInput(
                    "mystery",
                    "Unknown Caramel",
                    500m,
                    null,
                    ExtractBasis.AsIs,
                    null,
                    120m,
                    true
                ),
                new FermentableInput(
                    "dry-no-m",
                    "Munich Dry",
                    500m,
                    80.0m,
                    ExtractBasis.DryBasis,
                    null,
                    15m,
                    true
                ),
            ],
            EfficiencyPercent: 75.0m
        );

        CalculationResult<OriginalGravityData> result = this.calculator.CalculateOriginalGravity(
            request
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(MetricStatus.Partial, result.Data.OriginalGravitySg.Status);
        Assert.Equal(2400.00m, result.Data.TotalExtractG.Value);
        Assert.Equal(["mystery", "dry-no-m"], result.Data.ExcludedFermentableIds);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingFermentableExtract && m.TargetId == "mystery"
        );
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingFermentableMoisture && m.TargetId == "dry-no-m"
        );
    }

    // Reference: Grain bill reduced from 5000 g to 4000 g preserving target OG = 14.183 °Brix -> ~16000 ml
    [Fact]
    public void RecalculateBatchForGrainBillChange_LessMaltPreservesTargetOgByScalingVolume()
    {
        BatchRecalculationRequest request = new(
            ActualFermentables:
            [
                new FermentableInput(
                    "pils",
                    "Pilsner Malt",
                    4000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    3.5m,
                    true
                ),
            ],
            TargetOgBrix: 14.183m,
            OriginalTargetVolumeMl: 20000m,
            EfficiencyPercent: 75.0m,
            EfficiencyBasis: EfficiencyBasis.IntoFermenter
        );

        CalculationResult<BatchRecalculationData> result =
            this.calculator.RecalculateBatchForGrainBillChange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(2400.00m, result.Data.TotalExtractG.Value);
        Assert.Equal(15999.68m, result.Data.PredictedIntoFermenterMl.Value);
        Assert.Equal(-4000.32m, result.Data.VolumeDeltaMl.Value);
        Assert.Equal(1.04616m, result.Data.OgAtOriginalVolumeSg.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "batch_volume_for_target_og" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void RecalculateBatchForGrainBillChange_MashExtractionWithKettleLoss_SeparatesPostBoilAndFermenterVolumes()
    {
        BatchRecalculationRequest request = new(
            ActualFermentables:
            [
                new FermentableInput(
                    "pils",
                    "Pilsner Malt",
                    5000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    3.5m,
                    true
                ),
            ],
            TargetOgBrix: 14.183m,
            EfficiencyPercent: 80.0m,
            EfficiencyBasis: EfficiencyBasis.MashExtraction,
            KettleLossMl: 2000m
        );

        CalculationResult<BatchRecalculationData> result =
            this.calculator.RecalculateBatchForGrainBillChange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(21332.91m, result.Data.PredictedPostBoilMl.Value);
        Assert.Equal(19332.91m, result.Data.PredictedIntoFermenterMl.Value);
    }

    // Reference: Glenn Tinseth (1997), 30 g @ 12% AA, 60 min, 1.050 SG, 20000 ml
    // WholeLeaf (1.00x) -> U=0.23066, 41.52 IBU; Plug (1.02x) -> 42.35 IBU; Pellet (1.10x) -> 45.67 IBU
    [Theory]
    [InlineData(HopForm.WholeLeaf, 1.00, 0.23066, 41.52)]
    [InlineData(HopForm.Plug, 1.02, 0.23528, 42.35)]
    [InlineData(HopForm.Pellet, 1.10, 0.25373, 45.67)]
    public void CalculateBitterness_TinsethReferenceByHopForm_MatchesExpectedIbuAndRecordsAssumption(
        HopForm hopForm,
        double expectedMultDouble,
        double expectedUtilDouble,
        double expectedIbuDouble
    )
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput("h1", "Magnum", 30m, 12.0m, TimeSpan.FromMinutes(60), hopForm),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);
        Assert.Equal((decimal)expectedIbuDouble, result.Data.TotalIbu.Value);

        HopBitternessContribution addition = Assert.Single(result.Data.Additions);
        Assert.Equal((decimal)expectedUtilDouble, addition.Utilization.Value);
        Assert.Equal((decimal)expectedMultDouble, addition.AppliedFormMultiplier);
        Assert.Contains(result.Assumptions, a => a.ParameterName == "HopUtilizationMultiplier[h1]");
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "tinseth_ibu" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateBitterness_MissingHopAlphaAcidOnOneHop_ReturnsPartialWithSpecificMissingInput()
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput(
                    "bittering",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.WholeLeaf
                ),
                new HopAdditionInput(
                    "aroma",
                    "Cascade Mystery",
                    25m,
                    null,
                    TimeSpan.FromMinutes(15),
                    HopForm.Pellet
                ),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        Assert.Equal(MetricStatus.Partial, result.Data.TotalIbu.Status);
        Assert.Equal(41.52m, result.Data.TotalIbu.Value);
        Assert.Equal(["aroma"], result.Data.ExcludedHopIds);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.TotalIbu.CompletenessNote));

        CalculationDiagnostic missing = Assert.Single(result.MissingInputs);
        Assert.Equal(DiagnosticCodes.MissingHopAlphaAcid, missing.Code);
        Assert.Equal("aroma", missing.TargetId);
        Assert.False(string.IsNullOrWhiteSpace(missing.RecommendedQuestion));
    }

    [Fact]
    public void CalculateBitterness_MissingHopFormWithoutCustomMultiplier_DoesNotDefaultToPellet()
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm: null
                ),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.NotNull(result.Data);
        Assert.Null(result.Data.TotalIbu.Value);

        CalculationDiagnostic missing = Assert.Single(result.MissingInputs);
        Assert.Equal(DiagnosticCodes.MissingHopForm, missing.Code);
        Assert.Equal("h1", missing.TargetId);
        Assert.NotNull(missing.AllowedValues);
        Assert.Contains("Pellet", missing.AllowedValues);
        Assert.Contains("WholeLeaf", missing.AllowedValues);
    }

    [Fact]
    public void CalculateBitterness_CustomUtilizationMultiplierOverridesNullHopForm()
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm: null,
                    CustomUtilizationMultiplier: 1.00m
                ),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(41.52m, result.Data.TotalIbu.Value);
        Assert.Contains(
            result.Assumptions,
            a =>
                a.Source == AssumptionSource.ExplicitInput
                && a.ParameterName == "HopUtilizationMultiplier[h1]"
        );
    }

    [Fact]
    public void CalculateBitterness_FlameoutAndEmptyHops_HandleZeroWithoutRequiringBoilGravity()
    {
        CalculationResult<BitternessData> emptyResult = this.calculator.CalculateBitterness(
            new BitternessRequest(20000m, [], BoilGravitySg: null)
        );
        Assert.Equal(CalculationStatus.Success, emptyResult.Status);
        Assert.Empty(emptyResult.MissingInputs);
        Assert.Equal(0.00m, emptyResult.Data!.TotalIbu.Value);

        CalculationResult<BitternessData> flameoutResult = this.calculator.CalculateBitterness(
            new BitternessRequest(
                20000m,
                [new HopAdditionInput("fo", "Citra", 50m, 13.0m, TimeSpan.Zero, HopForm.Pellet)],
                BoilGravitySg: null
            )
        );
        Assert.Equal(CalculationStatus.Success, flameoutResult.Status);
        Assert.Equal(0.00m, flameoutResult.Data!.TotalIbu.Value);
        Assert.Contains(
            flameoutResult.Warnings,
            w => w.Code == DiagnosticCodes.FlameoutHopNotModeledWarning
        );
    }

    // Reference: Dan Morey (1998) MCU -> SRM -> EBC (5000 g @ 5.0 EBC in 20000 ml -> MCU=5.2953, SRM=4.68, EBC=9.22)
    [Fact]
    public void CalculateColor_MoreyReference_MatchesMcuSrmEbc()
    {
        ColorRequest request = new(
            BatchVolumeMl: 20000m,
            Fermentables: [new FermentableInput("pale", "Pale Malt", 5000m, ColorEbc: 5.0m)]
        );

        CalculationResult<ColorData> result = this.calculator.CalculateColor(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data);
        Assert.Equal(5.2953m, result.Data.Mcu.Value);
        Assert.Equal(4.68m, result.Data.Srm.Value);
        Assert.Equal(9.22m, result.Data.Ebc.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "morey_color_ebc" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateColor_ImperialStoutAbove50Srm_EmitsMoreyUpperRangeWarning()
    {
        ColorRequest request = new(
            BatchVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput("pale", "Pale Malt", 4500m, ColorEbc: 5.0m),
                new FermentableInput("roast", "Roasted Barley", 1000m, ColorEbc: 1200.0m),
            ]
        );

        CalculationResult<ColorData> result = this.calculator.CalculateColor(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(67.46m, result.Data.Srm.Value);
        Assert.Equal(132.89m, result.Data.Ebc.Value);
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.MoreyUpperRangeWarning);
    }

    // Reference: Balling (1843) / ASBC Beer-6: OG=1.050, FG=1.010 -> AA=79.33%, RE=4.337 °P, RA=64.99%, ABW=4.16%, ABV=5.32%
    [Fact]
    public void CalculateFermentationAndAlcohol_MeasuredOgAndFg_MatchesBallingAsbcReference()
    {
        FermentationAndAlcoholRequest request = new(
            OriginalGravitySg: 1.050m,
            MeasuredFinalGravitySg: 1.010m
        );

        CalculationResult<FermentationAndAlcoholData> result =
            this.calculator.CalculateFermentationAndAlcohol(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.IsAlcoholFromMeasuredFg);
        Assert.Equal(79.33m, result.Data.ApparentAttenuationPercent.Value);
        Assert.Equal(4.337m, result.Data.RealExtractPlato.Value);
        Assert.Equal(64.99m, result.Data.RealAttenuationPercent.Value);
        Assert.Equal(4.16m, result.Data.AbwPercent.Value);
        Assert.Equal(5.32m, result.Data.AbvPercent.Value);
        Assert.Equal(46.12m, result.Data.CaloriesKcalPer100Ml.Value);
        Assert.Equal(230.6m, result.Data.CaloriesKcalPer500Ml.Value);
        Assert.Equal(4.28m, result.Data.CarbohydratesGPer100Ml.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "asbc_balling_abv" && f.FormulaVersion == "1.0.0"
        );
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "asbc_beer33_calories" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateFermentationAndAlcohol_PredictedFromYeastAttenuation_ForecastsFgAndAbv()
    {
        FermentationAndAlcoholRequest request = new(
            OriginalGravitySg: 1.050m,
            YeastApparentAttenuationPercent: 75.0m
        );

        CalculationResult<FermentationAndAlcoholData> result =
            this.calculator.CalculateFermentationAndAlcohol(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.IsAlcoholFromMeasuredFg);
        Assert.Equal(1.01210m, result.Data.PredictedFinalGravitySg.Value);
        Assert.Equal(5.04m, result.Data.AbvPercent.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.MeasuredFinalGravitySg.Status);
    }

    [Fact]
    public void CalculateFermentationAndAlcohol_FinalGravityHigherThanOriginal_ReturnsInvalidInput()
    {
        FermentationAndAlcoholRequest request = new(
            OriginalGravitySg: 1.045m,
            MeasuredFinalGravitySg: 1.052m
        );

        CalculationResult<FermentationAndAlcoholData> result =
            this.calculator.CalculateFermentationAndAlcohol(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Contains(
            result.Errors,
            e => e.Code == DiagnosticCodes.FinalGravityExceedsOriginalGravity
        );
    }

    // Reference: IBU-preserving hop substitution (Magnum 30 g @ 12.0% -> 14.2% = 25.35 g)
    [Fact]
    public void SubstituteHop_AlphaAcidFormAndBoilTimeChanges_MatchesTinsethRatio()
    {
        CalculationResult<HopSubstitutionData> aaOnly = this.calculator.SubstituteHop(
            new HopSubstitutionRequest(30m, 12.0m, 14.2m)
        );

        Assert.Equal(CalculationStatus.Success, aaOnly.Status);
        Assert.Equal(25.35m, aaOnly.Data!.ReplacementMassG.Value);

        CalculationResult<HopSubstitutionData> leafToPellet = this.calculator.SubstituteHop(
            new HopSubstitutionRequest(
                OriginalMassG: 30m,
                OriginalAlphaAcidPercent: 12.0m,
                ReplacementAlphaAcidPercent: 14.2m,
                OriginalHopForm: HopForm.WholeLeaf,
                ReplacementHopForm: HopForm.Pellet
            )
        );

        Assert.Equal(CalculationStatus.Success, leafToPellet.Status);
        Assert.Equal(23.05m, leafToPellet.Data!.ReplacementMassG.Value);

        CalculationResult<HopSubstitutionData> boilTimeChange = this.calculator.SubstituteHop(
            new HopSubstitutionRequest(
                OriginalMassG: 30m,
                OriginalAlphaAcidPercent: 12.0m,
                ReplacementAlphaAcidPercent: 12.0m,
                OriginalBoilTime: TimeSpan.FromMinutes(60),
                ReplacementBoilTime: TimeSpan.FromMinutes(30)
            )
        );

        Assert.Equal(CalculationStatus.Success, boilTimeChange.Status);
        Assert.Equal(39.04m, boilTimeChange.Data!.ReplacementMassG.Value);
    }

    [Fact]
    public void SubstituteHop_MissingAlphaAcidOrOneSidedForm_ReturnsUnavailableWithoutHiddenDefaults()
    {
        CalculationResult<HopSubstitutionData> missingAa = this.calculator.SubstituteHop(
            new HopSubstitutionRequest(30m, 12.0m, null)
        );
        Assert.Equal(CalculationStatus.Unavailable, missingAa.Status);
        Assert.Contains(
            missingAa.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingHopAlphaAcid
        );

        CalculationResult<HopSubstitutionData> oneSidedForm = this.calculator.SubstituteHop(
            new HopSubstitutionRequest(
                30m,
                12.0m,
                14.0m,
                OriginalHopForm: HopForm.WholeLeaf,
                ReplacementHopForm: null
            )
        );
        Assert.Equal(CalculationStatus.Unavailable, oneSidedForm.Status);
        Assert.Contains(oneSidedForm.MissingInputs, m => m.Code == DiagnosticCodes.MissingHopForm);
    }

    [Fact]
    public void SubstituteFermentable_SameBasisAndCrossMashToDme_PreservesExtract()
    {
        CalculationResult<FermentableSubstitutionData> maltToMalt =
            this.calculator.SubstituteFermentable(
                new FermentableSubstitutionRequest(
                    OriginalMassG: 5000m,
                    OriginalExtractPercent: 80.0m,
                    OriginalExtractBasis: ExtractBasis.AsIs,
                    OriginalMoisturePercent: null,
                    ReplacementExtractPercent: 75.0m,
                    ReplacementExtractBasis: ExtractBasis.AsIs,
                    ReplacementMoisturePercent: null
                )
            );

        Assert.Equal(CalculationStatus.Success, maltToMalt.Status);
        Assert.Equal(5333.33m, maltToMalt.Data!.ReplacementMassG.Value);
        Assert.Equal(MetricStatus.Unavailable, maltToMalt.Data.PreservedExtractG.Status);

        CalculationResult<FermentableSubstitutionData> maltToDme =
            this.calculator.SubstituteFermentable(
                new FermentableSubstitutionRequest(
                    OriginalMassG: 5000m,
                    OriginalExtractPercent: 82.0m,
                    OriginalExtractBasis: ExtractBasis.DryBasis,
                    OriginalMoisturePercent: 4.0m,
                    ReplacementExtractPercent: 95.0m,
                    ReplacementExtractBasis: ExtractBasis.AsIs,
                    ReplacementMoisturePercent: null,
                    OriginalAffectedByMashEfficiency: true,
                    ReplacementAffectedByMashEfficiency: false,
                    EfficiencyPercent: 75.0m
                )
            );

        Assert.Equal(CalculationStatus.Success, maltToDme.Status);
        Assert.Equal(3107.37m, maltToDme.Data!.ReplacementMassG.Value);
        Assert.Equal(2952.00m, maltToDme.Data.PreservedExtractG.Value);
    }

    [Fact]
    public void CalculateRecipeSummary_UnknownHopAlpha_StillCalculatesExactOgColorAndAbvWhileBitternessIsPartial()
    {
        RecipeSummaryRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "pale",
                    "Pale Malt",
                    5000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    5.0m,
                    true
                ),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.WholeLeaf
                ),
                new HopAdditionInput(
                    "h2",
                    "Unknown Aroma",
                    20m,
                    null,
                    TimeSpan.FromMinutes(10),
                    HopForm.Pellet
                ),
            ],
            EfficiencyPercent: 75.0m,
            BoilGravitySg: 1.050m,
            YeastApparentAttenuationPercent: 75.0m
        );

        CalculationResult<RecipeSummaryData> result = this.calculator.CalculateRecipeSummary(
            request
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);

        Assert.Equal(
            MetricStatus.Calculated,
            result.Data.OriginalGravity!.OriginalGravitySg.Status
        );
        Assert.Equal(1.05762m, result.Data.OriginalGravity.OriginalGravitySg.Value);

        Assert.Equal(MetricStatus.Calculated, result.Data.Color!.Ebc.Status);
        Assert.Equal(9.22m, result.Data.Color.Ebc.Value);

        Assert.Equal(
            MetricStatus.Calculated,
            result.Data.FermentationAndAlcohol!.AbvPercent.Status
        );
        Assert.NotNull(result.Data.FermentationAndAlcohol.AbvPercent.Value);

        Assert.Equal(MetricStatus.Partial, result.Data.Bitterness!.TotalIbu.Status);
        Assert.Equal(41.52m, result.Data.Bitterness.TotalIbu.Value);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingHopAlphaAcid && m.TargetId == "h2"
        );
    }

    [Fact]
    public void CalculateRecipeSummary_NonPositiveTargetVolume_ReturnsSingleNonPositiveVolumeError()
    {
        RecipeSummaryRequest request = new(
            TargetVolumeMl: 0m,
            Fermentables:
            [
                new FermentableInput(
                    "pale",
                    "Pale Malt",
                    5000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    5.0m,
                    true
                ),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.Pellet
                ),
            ],
            EfficiencyPercent: 75.0m,
            BoilGravitySg: 1.050m
        );

        CalculationResult<RecipeSummaryData> result = this.calculator.CalculateRecipeSummary(
            request
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        CalculationDiagnostic error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.NonPositiveVolume, error.Code);
        Assert.Equal(nameof(RecipeSummaryRequest.TargetVolumeMl), error.Field);
    }

    [Fact]
    public void CalculateRecipeSummary_PartialExtractWithPreBoilVolume_DoesNotDeriveExactBoilGravityForBitterness()
    {
        RecipeSummaryRequest request = new(
            TargetVolumeMl: 20000m,
            Fermentables:
            [
                new FermentableInput(
                    "pale",
                    "Pale Malt",
                    4000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    5.0m,
                    true
                ),
                new FermentableInput(
                    "mystery",
                    "Unknown Adjunct",
                    1000m,
                    null,
                    ExtractBasis.AsIs,
                    null,
                    10.0m,
                    true
                ),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.WholeLeaf
                ),
            ],
            EfficiencyPercent: 75.0m,
            PreBoilVolumeMl: 24000m
        );

        CalculationResult<RecipeSummaryData> result = this.calculator.CalculateRecipeSummary(
            request
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(MetricStatus.Partial, result.Data.OriginalGravity!.TotalExtractG.Status);
        Assert.Equal(MetricStatus.Unavailable, result.Data.Bitterness!.TotalIbu.Status);
        Assert.Null(result.Data.Bitterness.TotalIbu.Value);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingBoilGravity);
    }

    // Reference: Tinseth + Malowicki (2005) Arrhenius equivalent minutes (Ea/R=9773K):
    // 30 g 12% Pellet, 20 min @ 80 C -> effMin = 4.538 min -> U = 0.04632 -> 8.34 IBU
    [Fact]
    public void CalculateBitterness_WhirlpoolHopStand_MatchesMalowickiArrheniusReference()
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput(
                    "wp1",
                    "Citra Whirlpool",
                    30m,
                    12.0m,
                    TimeSpan.Zero,
                    HopForm.Pellet,
                    WhirlpoolTime: TimeSpan.FromMinutes(20),
                    WhirlpoolTemperatureC: 80.0m
                ),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data);
        Assert.Equal(8.34m, result.Data.TotalIbu.Value);
        HopBitternessContribution item = Assert.Single(result.Data.Additions);
        Assert.Equal(0.04632m, item.Utilization.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "tinseth_malowicki_whirlpool_ibu" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: Combined 60 min boil + 30 min whirlpool @ 95 C (WholeLeaf, 30 g, 12% AA, 1.050 SG, 20 L)
    // Equivalent time = 60 + 30 * 0.7007 = 81.02 min -> f_T = 0.23153 < 1/4.15 (0.24096), U = 0.24375, IBU = 43.88
    [Fact]
    public void CalculateBitterness_CombinedBoilAndWhirlpool_RespectsTinsethAsymptote()
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput(
                    "comb1",
                    "Magnum Boil Plus Steep",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.WholeLeaf,
                    WhirlpoolTime: TimeSpan.FromMinutes(30),
                    WhirlpoolTemperatureC: 95.0m
                ),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(43.88m, result.Data.TotalIbu.Value);
        HopBitternessContribution item = Assert.Single(result.Data.Additions);
        Assert.Equal(0.24375m, item.Utilization.Value);
        // Must stay strictly below Tinseth asymptotic ceiling: bignessFactor(1.050) * (1 / 4.15) = 0.25368
        Assert.True(item.Utilization.Value < 0.25368m);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "tinseth_malowicki_whirlpool_ibu" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateBitterness_WhirlpoolMissingTemperature_ReturnsUnavailableWithDiagnostic()
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput(
                    "wp1",
                    "Mosaic",
                    40m,
                    12.5m,
                    TimeSpan.Zero,
                    HopForm.Pellet,
                    WhirlpoolTime: TimeSpan.FromMinutes(20),
                    WhirlpoolTemperatureC: null
                ),
            ],
            BoilGravitySg: 1.050m
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingWhirlpoolTemperature && m.TargetId == "wp1"
        );
    }

    // Reference: Mark Garetz (1994) hop aging model
    [Theory]
    [InlineData(6.0, 50.0, 20.0, 182.5, HopPackagingType.LooseOpen, 3.00, 50.0)]
    [InlineData(6.0, 50.0, -10.0, 365.0, HopPackagingType.VacuumMylar, 5.05, 84.1)]
    [InlineData(12.0, 20.0, 5.0, 365.0, HopPackagingType.VacuumMylar, 10.73, 89.4)]
    public void CalculateAgedHopAlphaAcid_GaretzReference_MatchesExpectedRemainingAlphaAcid(
        double initialAa,
        double hsi,
        double storageTempC,
        double ageDays,
        HopPackagingType packaging,
        double expectedAa,
        double expectedRetainedPct
    )
    {
        HopAgingRequest request = new(
            InitialAlphaAcidPercent: (decimal)initialAa,
            HopStorageIndexPercent: (decimal)hsi,
            StorageTempC: (decimal)storageTempC,
            AgeDays: (decimal)ageDays,
            PackagingType: packaging
        );

        CalculationResult<HopAgingData> result = this.calculator.CalculateAgedHopAlphaAcid(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal((decimal)expectedAa, result.Data.RemainingAlphaAcidPercent.Value);
        Assert.Equal((decimal)expectedRetainedPct, result.Data.RetainedPercent.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "garetz_hop_aging" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateAgedHopAlphaAcid_MissingHsiAndPackaging_ReturnsUnavailableWithoutHiddenDefaults()
    {
        HopAgingRequest request = new(
            InitialAlphaAcidPercent: 12.0m,
            HopStorageIndexPercent: null,
            StorageTempC: 4.0m,
            AgeDays: 180m,
            PackagingType: null
        );

        CalculationResult<HopAgingData> result = this.calculator.CalculateAgedHopAlphaAcid(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingHopStorageIndex
        );
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingHopPackaging);
    }

    // Reference: Jackie Rager (1990) Zymurgy: 30 g @ 12% AA, 60 min, 20 L
    // 1.050 WholeLeaf -> U=0.30820, 55.48 IBU; 1.050 Pellet -> U=0.33901, 61.02 IBU; 1.070 WholeLeaf (GA=0.1) -> U=0.28018, 50.43 IBU
    [Theory]
    [InlineData(1.050, HopForm.WholeLeaf, 0.30820, 55.48)]
    [InlineData(1.050, HopForm.Pellet, 0.33901, 61.02)]
    [InlineData(1.070, HopForm.WholeLeaf, 0.28018, 50.43)]
    public void CalculateBitterness_RagerMethod_MatchesReferenceUtilizationAndGravityAdjustment(
        double boilSg,
        HopForm hopForm,
        double expectedUtil,
        double expectedIbu
    )
    {
        BitternessRequest request = new(
            BatchVolumeMl: 20000m,
            HopAdditions:
            [
                new HopAdditionInput("h1", "Magnum", 30m, 12.0m, TimeSpan.FromMinutes(60), hopForm),
            ],
            BoilGravitySg: (decimal)boilSg,
            IbuMethod: IbuMethod.Rager
        );

        CalculationResult<BitternessData> result = this.calculator.CalculateBitterness(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal((decimal)expectedIbu, result.Data.TotalIbu.Value);
        Assert.Equal((decimal)expectedUtil, Assert.Single(result.Data.Additions).Utilization.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "rager_ibu" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void ScaleRecipe_VolumeEfficiencyIbuCompensatedAndLinearFallback_ScalesAllComponentsCorrectly()
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 25000m,
            Fermentables:
            [
                new FermentableInput(
                    "pils",
                    "Pilsner Malt",
                    5000m,
                    80.0m,
                    ExtractBasis.AsIs,
                    null,
                    3.5m,
                    AffectedByMashEfficiency: true
                ),
                new FermentableInput(
                    "sugar",
                    "Candi Sugar",
                    500m,
                    100.0m,
                    ExtractBasis.AsIs,
                    null,
                    1.0m,
                    AffectedByMashEfficiency: false
                ),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.WholeLeaf
                ),
                new HopAdditionInput(
                    "h2",
                    "Unknown Aroma",
                    20m,
                    null,
                    TimeSpan.FromMinutes(10),
                    HopForm.Pellet
                ),
            ],
            OtherAdditions: [new ScalableAdditionInput("y1", "US-05", 11.5m, "g")],
            OriginalEfficiencyPercent: 75.0m,
            TargetEfficiencyPercent: 70.0m,
            OriginalBoilGravitySg: 1.050m,
            TargetBoilGravitySg: 1.060m
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(1.2500m, result.Data.VolumeScaleFactor.Value);

        // Mashed malt scales by volume * (75/70) = 6696.43 g; sugar scales by volume only = 625.00 g
        Assert.Contains(
            result.Data.Fermentables,
            f => f.Id == "pils" && f.ScaledMassG.Value == 6696.43m
        );
        Assert.Contains(
            result.Data.Fermentables,
            f => f.Id == "sugar" && f.ScaledMassG.Value == 625.00m
        );

        // Hop 1 is IBU-compensated for 1.050 -> 1.060 boil gravity (41.03 g preserving 41.52 IBU)
        ScaledHopResult hop1 = Assert.Single(result.Data.HopAdditions, h => h.Id == "h1");
        Assert.True(hop1.IsIbuCompensated);
        Assert.Equal(41.03m, hop1.ScaledMassG.Value);
        Assert.Equal(41.52m, hop1.PreservedIbu.Value);

        // Hop 2 has null AA -> linear volume scaling (25.00 g) + Partial + warning + missing AA diagnostic
        ScaledHopResult hop2 = Assert.Single(result.Data.HopAdditions, h => h.Id == "h2");
        Assert.False(hop2.IsIbuCompensated);
        Assert.Equal(MetricStatus.Partial, hop2.ScaledMassG.Status);
        Assert.Equal(25.00m, hop2.ScaledMassG.Value);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.HopScalingLinearFallbackWarning && w.TargetId == "h2"
        );
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingHopAlphaAcid && m.TargetId == "h2"
        );

        // Yeast scales linearly by volume (11.5 * 1.25 = 14.38 g)
        Assert.Contains(
            result.Data.OtherAdditions,
            a => a.Id == "y1" && a.ScaledQuantity.Value == 14.38m
        );
        Assert.Contains(
            result.FormulasUsed,
            f =>
                f.FormulaKey == "recipe_scaling_volume_efficiency_ibu"
                && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void ScaleRecipe_OneSidedEfficiency_ReturnsUnavailableWithMissingEfficiency()
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 25000m,
            Fermentables:
            [
                new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
            ],
            OriginalEfficiencyPercent: 75.0m,
            TargetEfficiencyPercent: null
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingEfficiency);
    }

    [Fact]
    public void ScaleRecipe_WhirlpoolHopAddition_PreservedIbuCarriesWhirlpoolFormulaMetadata()
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 25000m,
            Fermentables:
            [
                new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "wp1",
                    "Citra Whirlpool",
                    30m,
                    12.0m,
                    TimeSpan.Zero,
                    HopForm.Pellet,
                    WhirlpoolTime: TimeSpan.FromMinutes(20),
                    WhirlpoolTemperatureC: 80.0m
                ),
            ],
            OriginalBoilGravitySg: 1.050m,
            TargetBoilGravitySg: 1.050m
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        ScaledHopResult scaledWp = Assert.Single(result.Data.HopAdditions);
        Assert.True(scaledWp.IsIbuCompensated);
        Assert.Equal(37.50m, scaledWp.ScaledMassG.Value);
        Assert.Equal(8.34m, scaledWp.PreservedIbu.Value);
        Assert.NotNull(scaledWp.PreservedIbu.Formula);
        Assert.Equal("tinseth_malowicki_whirlpool_ibu", scaledWp.PreservedIbu.Formula.FormulaKey);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "tinseth_malowicki_whirlpool_ibu" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void ScaleRecipe_ValidCustomUtilizationMultiplier110_CompensatesIbuAcross20LTo30L()
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 30000m,
            Fermentables:
            [
                new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "mag1",
                    "Magnum",
                    20m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm: null,
                    CustomUtilizationMultiplier: 1.1m
                ),
            ],
            OriginalBoilGravitySg: 1.050m,
            TargetBoilGravitySg: 1.050m
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        ScaledHopResult hop = Assert.Single(result.Data.HopAdditions);
        Assert.True(hop.IsIbuCompensated);
        Assert.Equal(30.00m, hop.ScaledMassG.Value);
        Assert.Equal(30.45m, hop.PreservedIbu.Value);
    }

    [Theory]
    [InlineData(-1.0, IbuMethod.Tinseth, true, true)]
    [InlineData(0.0, IbuMethod.Tinseth, true, true)]
    [InlineData(3.01, IbuMethod.Tinseth, true, true)]
    [InlineData(-1.0, IbuMethod.Rager, true, true)]
    [InlineData(0.0, IbuMethod.Tinseth, false, false)]
    [InlineData(3.5, IbuMethod.Rager, false, false)]
    public void BitternessAndScaleRecipe_InvalidCustomUtilizationMultiplier_ReturnsInvalidInputWithFieldDiagnostic(
        double invalidMultiplierDouble,
        IbuMethod ibuMethod,
        bool includeAlphaAndGravity,
        bool contributeIbu
    )
    {
        decimal invalidMultiplier = (decimal)invalidMultiplierDouble;
        HopAdditionInput hop = new(
            "h1",
            "Magnum",
            MassG: contributeIbu ? 20m : 0m,
            AlphaAcidPercent: includeAlphaAndGravity ? 12.0m : null,
            BoilTime: contributeIbu ? TimeSpan.FromMinutes(60) : TimeSpan.Zero,
            HopForm: null,
            CustomUtilizationMultiplier: invalidMultiplier
        );

        CalculationResult<BitternessData> bitternessResult = this.calculator.CalculateBitterness(
            new BitternessRequest(
                BatchVolumeMl: 20000m,
                HopAdditions: [hop],
                BoilGravitySg: includeAlphaAndGravity ? 1.050m : null,
                IbuMethod: ibuMethod
            )
        );

        Assert.Equal(CalculationStatus.InvalidInput, bitternessResult.Status);
        Assert.Null(bitternessResult.Data);
        Assert.Contains(
            bitternessResult.Errors,
            e => e.Field == "HopAdditions[0].CustomUtilizationMultiplier" && e.TargetId == "h1"
        );

        CalculationResult<RecipeScalingData> scalingResult = this.calculator.ScaleRecipe(
            new RecipeScalingRequest(
                OriginalVolumeMl: 20000m,
                TargetVolumeMl: 30000m,
                Fermentables:
                [
                    new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
                ],
                HopAdditions: [hop],
                OriginalBoilGravitySg: includeAlphaAndGravity ? 1.050m : null,
                TargetBoilGravitySg: includeAlphaAndGravity ? 1.050m : null,
                IbuMethod: ibuMethod
            )
        );

        Assert.Equal(CalculationStatus.InvalidInput, scalingResult.Status);
        Assert.Null(scalingResult.Data);
        Assert.Contains(
            scalingResult.Errors,
            e => e.Field == "HopAdditions[0].CustomUtilizationMultiplier" && e.TargetId == "h1"
        );
    }

    [Fact]
    public void ScaleRecipe_ZeroDurationHopWithoutWhirlpool_ScalesLinearlyWithKnownZeroIbu()
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 30000m,
            Fermentables:
            [
                new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "fo1",
                    "Citra Flameout",
                    20m,
                    13.0m,
                    TimeSpan.Zero,
                    HopForm.Pellet
                ),
            ]
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        ScaledHopResult hop = Assert.Single(result.Data.HopAdditions);
        Assert.False(hop.IsIbuCompensated);
        Assert.Equal(MetricStatus.Calculated, hop.ScaledMassG.Status);
        Assert.Equal(30.00m, hop.ScaledMassG.Value);
        Assert.Equal(MetricStatus.Calculated, hop.PreservedIbu.Status);
        Assert.Equal(0m, hop.PreservedIbu.Value);
    }

    [Theory]
    [InlineData(IbuMethod.Tinseth)]
    [InlineData(IbuMethod.Rager)]
    public void ScaleRecipe_MissingBoilGravity_RetainsLinearMassUnavailableIbuAndWarning(
        IbuMethod ibuMethod
    )
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 30000m,
            Fermentables:
            [
                new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    20m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.Pellet
                ),
            ],
            OriginalBoilGravitySg: null,
            TargetBoilGravitySg: null,
            IbuMethod: ibuMethod
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        ScaledHopResult hop = Assert.Single(result.Data.HopAdditions);
        Assert.False(hop.IsIbuCompensated);
        Assert.Equal(MetricStatus.Partial, hop.ScaledMassG.Status);
        Assert.Equal(30.00m, hop.ScaledMassG.Value);
        Assert.Equal(MetricStatus.Unavailable, hop.PreservedIbu.Status);
        Assert.Null(hop.PreservedIbu.Value);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.HopScalingLinearFallbackWarning && w.TargetId == "h1"
        );
    }

    [Fact]
    public void ScaleRecipe_RagerMethod_CompensatesIbuAcrossVolumeAndBoilGravityChange()
    {
        RecipeScalingRequest request = new(
            OriginalVolumeMl: 20000m,
            TargetVolumeMl: 30000m,
            Fermentables:
            [
                new FermentableInput("pils", "Pilsner Malt", 5000m, 80.0m, ExtractBasis.AsIs),
            ],
            HopAdditions:
            [
                new HopAdditionInput(
                    "h1",
                    "Magnum",
                    30m,
                    12.0m,
                    TimeSpan.FromMinutes(60),
                    HopForm.WholeLeaf
                ),
            ],
            OriginalBoilGravitySg: 1.050m,
            TargetBoilGravitySg: 1.070m,
            IbuMethod: IbuMethod.Rager
        );

        CalculationResult<RecipeScalingData> result = this.calculator.ScaleRecipe(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        ScaledHopResult hop = Assert.Single(result.Data.HopAdditions);
        Assert.True(hop.IsIbuCompensated);
        Assert.Equal(49.50m, hop.ScaledMassG.Value);
        Assert.Equal(55.48m, hop.PreservedIbu.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "rager_ibu" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateRecipeSummary_AndDirectFermentation_DistinguishesCalculatedOgPredictedFgAndMeasuredFgProvenance()
    {
        static RecipeSummaryRequest BuildSummaryRequest(
            decimal? attenuationPercent,
            decimal? measuredFgSg
        ) =>
            new(
                TargetVolumeMl: 20000m,
                Fermentables:
                [
                    new FermentableInput(
                        "pils",
                        "Pilsner Malt",
                        4500m,
                        80.0m,
                        ExtractBasis.DryBasis,
                        MoisturePercent: 4.0m,
                        ColorEbc: 3.5m
                    ),
                ],
                HopAdditions:
                [
                    new HopAdditionInput(
                        "magnum",
                        "Magnum",
                        25m,
                        12.0m,
                        TimeSpan.FromMinutes(60),
                        HopForm.Pellet
                    ),
                ],
                EfficiencyPercent: 75.0m,
                EfficiencyBasis: EfficiencyBasis.IntoFermenter,
                EfficiencySource: AssumptionSource.ExplicitInput,
                PreBoilVolumeMl: 24000m,
                YeastApparentAttenuationPercent: attenuationPercent,
                MeasuredFinalGravitySg: measuredFgSg
            );

        // 1. Neither attenuation nor measured FG -> Partial, MissingYeastAttenuation, OG/IBU/Color calculated, FG/ABV unavailable, no AbvBasis
        var neither = this.calculator.CalculateRecipeSummary(BuildSummaryRequest(null, null));
        Assert.Equal(CalculationStatus.Partial, neither.Status);
        Assert.Contains(
            neither.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingYeastAttenuation
        );
        Assert.Equal(
            MetricStatus.Calculated,
            neither.Data!.OriginalGravity!.OriginalGravitySg.Status
        );
        Assert.True(neither.Data.Bitterness!.TotalIbu.Value > 0m);
        Assert.True(neither.Data.Color!.Ebc.Value > 0m);
        Assert.Equal(
            MetricStatus.Unavailable,
            neither.Data.FermentationAndAlcohol!.PredictedFinalGravitySg.Status
        );
        Assert.Null(neither.Data.FermentationAndAlcohol.PredictedFinalGravitySg.Value);
        Assert.Equal(
            MetricStatus.Unavailable,
            neither.Data.FermentationAndAlcohol.PredictedFinalGravityBrix.Status
        );
        Assert.Null(neither.Data.FermentationAndAlcohol.PredictedFinalGravityBrix.Value);
        Assert.Equal(
            MetricStatus.Unavailable,
            neither.Data.FermentationAndAlcohol.MeasuredFinalGravitySg.Status
        );
        Assert.Null(neither.Data.FermentationAndAlcohol.MeasuredFinalGravitySg.Value);
        Assert.Equal(
            MetricStatus.Unavailable,
            neither.Data.FermentationAndAlcohol.AbvPercent.Status
        );
        Assert.False(neither.Data.FermentationAndAlcohol.IsAlcoholFromMeasuredFg);
        Assert.DoesNotContain(neither.Assumptions, a => a.ParameterName == "AbvBasis");

        // 2. Attenuation only (75%) -> Success, predicted FG calculated, measured FG unavailable, AbvBasis names calculated OG + predicted FG
        var attenuationOnly = this.calculator.CalculateRecipeSummary(
            BuildSummaryRequest(75.0m, null)
        );
        Assert.Equal(CalculationStatus.Success, attenuationOnly.Status);
        Assert.Empty(attenuationOnly.MissingInputs);
        var attFerm = attenuationOnly.Data!.FermentationAndAlcohol!;
        Assert.Equal(MetricStatus.Calculated, attFerm.PredictedFinalGravitySg.Status);
        Assert.NotNull(attFerm.PredictedFinalGravitySg.Value);
        Assert.Equal(MetricStatus.Calculated, attFerm.PredictedFinalGravityBrix.Status);
        Assert.NotNull(attFerm.PredictedFinalGravityBrix.Value);
        Assert.Equal(MetricStatus.Unavailable, attFerm.MeasuredFinalGravitySg.Status);
        Assert.Null(attFerm.MeasuredFinalGravitySg.Value);
        Assert.Equal(MetricStatus.Calculated, attFerm.AbvPercent.Status);
        Assert.False(attFerm.IsAlcoholFromMeasuredFg);
        var attBasis = Assert.Single(
            attenuationOnly.Assumptions,
            a => a.ParameterName == "AbvBasis"
        );
        Assert.Equal(AssumptionSource.Derived, attBasis.Source);
        Assert.Contains(
            "calculated OG",
            attBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "predicted FG",
            attBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "measured OG",
            attBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );

        // 3. Measured FG only (1.018 SG, distinct from predicted ~1.012) -> Success, no MissingYeastAttenuation,
        //    predicted FG unavailable, measured FG calculated, ABV from measured FG, AbvBasis names calculated OG + measured FG (Derived)
        const decimal distinctMeasuredFgSg = 1.018m;
        Assert.NotEqual(distinctMeasuredFgSg, attFerm.PredictedFinalGravitySg.Value);
        var measuredOnly = this.calculator.CalculateRecipeSummary(
            BuildSummaryRequest(null, distinctMeasuredFgSg)
        );
        Assert.Equal(CalculationStatus.Success, measuredOnly.Status);
        Assert.Empty(measuredOnly.MissingInputs);
        var measFerm = measuredOnly.Data!.FermentationAndAlcohol!;
        Assert.Equal(MetricStatus.Unavailable, measFerm.PredictedFinalGravitySg.Status);
        Assert.Null(measFerm.PredictedFinalGravitySg.Value);
        Assert.Equal(MetricStatus.Unavailable, measFerm.PredictedFinalGravityBrix.Status);
        Assert.Null(measFerm.PredictedFinalGravityBrix.Value);
        Assert.Equal(MetricStatus.Calculated, measFerm.MeasuredFinalGravitySg.Status);
        Assert.Equal(distinctMeasuredFgSg, measFerm.MeasuredFinalGravitySg.Value);
        Assert.Equal(MetricStatus.Calculated, measFerm.AbvPercent.Status);
        Assert.True(measFerm.IsAlcoholFromMeasuredFg);
        Assert.NotEqual(attFerm.AbvPercent.Value, measFerm.AbvPercent.Value);
        var measBasis = Assert.Single(measuredOnly.Assumptions, a => a.ParameterName == "AbvBasis");
        Assert.Equal(AssumptionSource.Derived, measBasis.Source);
        Assert.Contains(
            "calculated OG",
            measBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "measured FG",
            measBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "measured OG",
            measBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );

        // 4. Both attenuation (75%) and measured FG (1.018) -> Success, predicted FG != measured FG, ABV matches measured FG,
        //    single AbvBasis naming calculated OG + measured FG (Derived)
        var both = this.calculator.CalculateRecipeSummary(
            BuildSummaryRequest(75.0m, distinctMeasuredFgSg)
        );
        Assert.Equal(CalculationStatus.Success, both.Status);
        Assert.Empty(both.MissingInputs);
        var bothFerm = both.Data!.FermentationAndAlcohol!;
        Assert.Equal(MetricStatus.Calculated, bothFerm.PredictedFinalGravitySg.Status);
        Assert.Equal(attFerm.PredictedFinalGravitySg.Value, bothFerm.PredictedFinalGravitySg.Value);
        Assert.Equal(
            attFerm.PredictedFinalGravityBrix.Value,
            bothFerm.PredictedFinalGravityBrix.Value
        );
        Assert.Equal(MetricStatus.Calculated, bothFerm.MeasuredFinalGravitySg.Status);
        Assert.Equal(distinctMeasuredFgSg, bothFerm.MeasuredFinalGravitySg.Value);
        Assert.NotEqual(
            bothFerm.PredictedFinalGravitySg.Value,
            bothFerm.MeasuredFinalGravitySg.Value
        );
        Assert.Equal(measFerm.AbvPercent.Value, bothFerm.AbvPercent.Value);
        Assert.True(bothFerm.IsAlcoholFromMeasuredFg);
        var bothBasis = Assert.Single(both.Assumptions, a => a.ParameterName == "AbvBasis");
        Assert.Equal(AssumptionSource.Derived, bothBasis.Source);
        Assert.Contains(
            "calculated OG",
            bothBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "measured FG",
            bothBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "measured OG",
            bothBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );

        // 5. Direct CalculateFermentationAndAlcohol API: does not claim caller's OG is necessarily measured; preserves numeric results & ExplicitInput source
        var directMeasured = this.calculator.CalculateFermentationAndAlcohol(
            new FermentationAndAlcoholRequest(
                OriginalGravitySg: 1.050m,
                MeasuredFinalGravitySg: 1.010m
            )
        );
        Assert.Equal(CalculationStatus.Success, directMeasured.Status);
        Assert.Equal(5.32m, directMeasured.Data!.AbvPercent.Value);
        Assert.True(directMeasured.Data.IsAlcoholFromMeasuredFg);
        Assert.Equal(MetricStatus.Unavailable, directMeasured.Data.PredictedFinalGravitySg.Status);
        Assert.Equal(1.010m, directMeasured.Data.MeasuredFinalGravitySg.Value);
        var directMeasBasis = Assert.Single(
            directMeasured.Assumptions,
            a => a.ParameterName == "AbvBasis"
        );
        Assert.Equal(AssumptionSource.ExplicitInput, directMeasBasis.Source);
        Assert.Contains(
            "provided OG",
            directMeasBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "measured FG",
            directMeasBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "measured OG",
            directMeasBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );

        var directPredicted = this.calculator.CalculateFermentationAndAlcohol(
            new FermentationAndAlcoholRequest(
                OriginalGravitySg: 1.050m,
                YeastApparentAttenuationPercent: 78.0m
            )
        );
        Assert.Equal(CalculationStatus.Success, directPredicted.Status);
        Assert.False(directPredicted.Data!.IsAlcoholFromMeasuredFg);
        var directPredBasis = Assert.Single(
            directPredicted.Assumptions,
            a => a.ParameterName == "AbvBasis"
        );
        Assert.Equal(AssumptionSource.Derived, directPredBasis.Source);
        Assert.Contains(
            "provided OG",
            directPredBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "predicted FG",
            directPredBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "measured OG",
            directPredBasis.ValueDescription,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Theory]
    [InlineData(IbuMethod.Tinseth)]
    [InlineData(IbuMethod.Rager)]
    public void CalculateBitterness_WithoutBoilGravity_PreservesFlameoutAndZeroMassWhileExcludingOnlyGravityDependentHops(
        IbuMethod ibuMethod
    )
    {
        HopAdditionInput flameoutA = new(
            "hop-a",
            "Citra",
            50m,
            13.0m,
            TimeSpan.Zero,
            HopForm.Pellet
        );
        HopAdditionInput boilB = new(
            "hop-b",
            "Magnum",
            30m,
            12.0m,
            TimeSpan.FromSeconds(3600),
            HopForm.Pellet
        );
        HopAdditionInput boilBMissingAa = boilB with { AlphaAcidPercent = null };
        HopAdditionInput zeroMassC = new(
            "hop-c",
            "Zero",
            0m,
            10.0m,
            TimeSpan.FromSeconds(3600),
            HopForm.Pellet
        );
        HopAdditionInput whirlpoolD = new(
            "hop-d",
            "Mosaic",
            40m,
            11.0m,
            TimeSpan.Zero,
            HopForm.Pellet,
            WhirlpoolTime: TimeSpan.FromSeconds(600),
            WhirlpoolTemperatureC: 85m
        );

        // 1. A alone: calculated 0 with FlameoutHopNotModeledWarning targeted to A.
        CalculationResult<BitternessData> aAlone = this.calculator.CalculateBitterness(
            new BitternessRequest(20000m, [flameoutA], BoilGravitySg: null, IbuMethod: ibuMethod)
        );
        Assert.Equal(CalculationStatus.Success, aAlone.Status);
        Assert.Equal(0.00m, aAlone.Data!.TotalIbu.Value);
        Assert.Empty(aAlone.Data.ExcludedHopIds);
        CalculationDiagnostic aAloneWarn = Assert.Single(
            aAlone.Warnings,
            w => w.Code == DiagnosticCodes.FlameoutHopNotModeledWarning
        );
        Assert.Equal("hop-a", aAloneWarn.TargetId);

        // 2. B alone: unavailable, excludes B.
        CalculationResult<BitternessData> bAlone = this.calculator.CalculateBitterness(
            new BitternessRequest(20000m, [boilB], BoilGravitySg: null, IbuMethod: ibuMethod)
        );
        Assert.Equal(CalculationStatus.Unavailable, bAlone.Status);
        Assert.Equal(MetricStatus.Unavailable, bAlone.Data!.TotalIbu.Status);
        Assert.Equal(["hop-b"], bAlone.Data.ExcludedHopIds);
        Assert.DoesNotContain(
            bAlone.Warnings,
            w => w.Code == DiagnosticCodes.FlameoutHopNotModeledWarning
        );

        // 3. A + B and B + A: unavailable total, exclude ONLY B, A keeps 0 IBU/utilization and single targeted warning, order preserved.
        foreach (
            var (hops, expectedOrder) in new (HopAdditionInput[], string[])[]
            {
                ([flameoutA, boilBMissingAa], ["hop-a", "hop-b"]),
                ([boilBMissingAa, flameoutA], ["hop-b", "hop-a"]),
            }
        )
        {
            CalculationResult<BitternessData> mixed = this.calculator.CalculateBitterness(
                new BitternessRequest(20000m, hops, BoilGravitySg: null, IbuMethod: ibuMethod)
            );
            Assert.Equal(CalculationStatus.Unavailable, mixed.Status);
            Assert.Equal(MetricStatus.Unavailable, mixed.Data!.TotalIbu.Status);
            Assert.Equal(["hop-b"], mixed.Data.ExcludedHopIds);
            Assert.Equal(expectedOrder, mixed.Data.Additions.Select(c => c.HopId).ToArray());

            HopBitternessContribution aContrib = Assert.Single(
                mixed.Data.Additions,
                c => c.HopId == "hop-a"
            );
            Assert.Equal(MetricStatus.Calculated, aContrib.Ibu.Status);
            Assert.Equal(0.00m, aContrib.Ibu.Value);
            Assert.Equal(MetricStatus.Calculated, aContrib.Utilization.Status);
            Assert.Equal(0.00000m, aContrib.Utilization.Value);

            HopBitternessContribution bContrib = Assert.Single(
                mixed.Data.Additions,
                c => c.HopId == "hop-b"
            );
            Assert.Equal(MetricStatus.Unavailable, bContrib.Ibu.Status);
            Assert.Contains(
                mixed.MissingInputs,
                m => m.Code == DiagnosticCodes.MissingHopAlphaAcid && m.TargetId == "hop-b"
            );
            CalculationDiagnostic missingBoilGravity = Assert.Single(
                mixed.MissingInputs,
                m => m.Code == DiagnosticCodes.MissingBoilGravity
            );
            Assert.Equal(
                $"Boil wort gravity (BoilGravitySg or BoilGravityBrix) is required for {ibuMethod} IBU calculation and is never defaulted silently.",
                missingBoilGravity.Message
            );

            CalculationDiagnostic warn = Assert.Single(
                mixed.Warnings,
                w => w.Code == DiagnosticCodes.FlameoutHopNotModeledWarning
            );
            Assert.Equal("hop-a", warn.TargetId);
        }

        // 4. Zero-mass hop alongside B is not excluded and gets no flameout warning; positive whirlpool IS excluded and NOT flameout.
        CalculationResult<BitternessData> zeroAndWp = this.calculator.CalculateBitterness(
            new BitternessRequest(
                20000m,
                [zeroMassC, whirlpoolD, boilB],
                BoilGravitySg: null,
                IbuMethod: ibuMethod
            )
        );
        Assert.Equal(CalculationStatus.Unavailable, zeroAndWp.Status);
        Assert.Equal(["hop-d", "hop-b"], zeroAndWp.Data!.ExcludedHopIds);
        Assert.DoesNotContain(
            zeroAndWp.Warnings,
            w => w.Code == DiagnosticCodes.FlameoutHopNotModeledWarning
        );
        HopBitternessContribution cContrib = Assert.Single(
            zeroAndWp.Data.Additions,
            c => c.HopId == "hop-c"
        );
        Assert.Equal(MetricStatus.Calculated, cContrib.Ibu.Status);
        Assert.Equal(0.00m, cContrib.Ibu.Value);

        // 5. Known gravity behavior preserved: A + B succeeds with positive total IBU, no exclusions, single warning on A.
        CalculationResult<BitternessData> knownGrav = this.calculator.CalculateBitterness(
            new BitternessRequest(
                20000m,
                [flameoutA, boilB],
                BoilGravitySg: 1.050m,
                IbuMethod: ibuMethod
            )
        );
        Assert.Equal(CalculationStatus.Success, knownGrav.Status);
        Assert.True(knownGrav.Data!.TotalIbu.Value > 0m);
        Assert.Empty(knownGrav.Data.ExcludedHopIds);
        Assert.Single(
            knownGrav.Warnings,
            w => w.Code == DiagnosticCodes.FlameoutHopNotModeledWarning && w.TargetId == "hop-a"
        );
    }

    [Fact]
    public void CalculateRecipeSummary_PartialOg_WithholdsOgDerivedFermentationMetricsPreservesMeasuredFgAndValidation()
    {
        static RecipeSummaryRequest BuildPartialOgRequest(
            decimal? attenuationPercent = null,
            decimal? measuredFgSg = null,
            decimal? measuredFgBrix = null
        ) =>
            new(
                TargetVolumeMl: 20000m,
                Fermentables:
                [
                    new FermentableInput(
                        "pale",
                        "Pale Malt",
                        4000m,
                        80.0m,
                        ExtractBasis.AsIs,
                        null,
                        5.0m,
                        true
                    ),
                    new FermentableInput(
                        "mystery",
                        "Unknown Adjunct",
                        1000m,
                        null,
                        ExtractBasis.AsIs,
                        null,
                        20.0m,
                        true
                    ),
                ],
                HopAdditions:
                [
                    new HopAdditionInput(
                        "h1",
                        "Magnum",
                        30m,
                        12.0m,
                        TimeSpan.FromMinutes(60),
                        HopForm.WholeLeaf
                    ),
                ],
                EfficiencyPercent: 75.0m,
                EfficiencyBasis: EfficiencyBasis.IntoFermenter,
                EfficiencySource: AssumptionSource.ExplicitInput,
                BoilGravitySg: 1.050m,
                YeastApparentAttenuationPercent: attenuationPercent,
                MeasuredFinalGravitySg: measuredFgSg,
                MeasuredFinalGravityBrix: measuredFgBrix
            );

        static void AssertNoOgDerivedFermentationMetrics(
            CalculationResult<RecipeSummaryData> result
        )
        {
            Assert.NotNull(result.Data);
            Assert.Equal(CalculationStatus.Partial, result.Status);
            Assert.Empty(result.Errors);

            // Partial OG and diagnostic preserved
            Assert.NotNull(result.Data.OriginalGravity);
            Assert.Equal(
                MetricStatus.Partial,
                result.Data.OriginalGravity.OriginalGravitySg.Status
            );
            Assert.Equal(1.04616m, result.Data.OriginalGravity.OriginalGravitySg.Value);
            Assert.Equal(
                MetricStatus.Partial,
                result.Data.OriginalGravity.OriginalGravityBrix.Status
            );
            Assert.Equal(
                MetricStatus.Partial,
                result.Data.OriginalGravity.OriginalGravityPlato.Status
            );
            Assert.Equal(["mystery"], result.Data.OriginalGravity.ExcludedFermentableIds);
            Assert.Contains(
                result.MissingInputs,
                m => m.Code == DiagnosticCodes.MissingFermentableExtract && m.TargetId == "mystery"
            );

            // Independent EBC and IBU preserved
            Assert.NotNull(result.Data.Color);
            Assert.Equal(MetricStatus.Calculated, result.Data.Color.Ebc.Status);
            Assert.True(result.Data.Color.Ebc.Value > 0m);
            Assert.NotNull(result.Data.Bitterness);
            Assert.Equal(MetricStatus.Calculated, result.Data.Bitterness.TotalIbu.Status);
            Assert.Equal(41.52m, result.Data.Bitterness.TotalIbu.Value);

            // No misleading fermentation assumptions or formulas
            Assert.DoesNotContain(result.Assumptions, a => a.ParameterName == "AbvBasis");
            Assert.DoesNotContain(
                result.Assumptions,
                a => a.ParameterName == nameof(RecipeSummaryRequest.YeastApparentAttenuationPercent)
            );
            Assert.DoesNotContain(
                result.FormulasUsed,
                f => f.FormulaKey == "yeast_attenuation_fg_prediction"
            );
            Assert.DoesNotContain(
                result.FormulasUsed,
                f => f.FormulaKey == "balling_asbc_beer6_abv"
            );
            Assert.DoesNotContain(result.FormulasUsed, f => f.FormulaKey == "asbc_beer33_calories");

            // All OG-derived fermentation metrics withheld
            FermentationAndAlcoholData? ferm = result.Data.FermentationAndAlcohol;
            if (ferm is not null)
            {
                Assert.NotEqual(MetricStatus.Calculated, ferm.OriginalGravitySg.Status);
                Assert.NotEqual(MetricStatus.Calculated, ferm.OriginalGravityBrix.Status);
                Assert.NotEqual(MetricStatus.Calculated, ferm.OriginalGravityPlato.Status);
                Assert.Equal(MetricStatus.Unavailable, ferm.PredictedFinalGravitySg.Status);
                Assert.Null(ferm.PredictedFinalGravitySg.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.PredictedFinalGravityBrix.Status);
                Assert.Null(ferm.PredictedFinalGravityBrix.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.PredictedFinalGravityPlato.Status);
                Assert.Null(ferm.PredictedFinalGravityPlato.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.ApparentAttenuationPercent.Status);
                Assert.Null(ferm.ApparentAttenuationPercent.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.RealExtractPlato.Status);
                Assert.Null(ferm.RealExtractPlato.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.RealAttenuationPercent.Status);
                Assert.Null(ferm.RealAttenuationPercent.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.AbwPercent.Status);
                Assert.Null(ferm.AbwPercent.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.AbvPercent.Status);
                Assert.Null(ferm.AbvPercent.Value);
                Assert.False(ferm.IsAlcoholFromMeasuredFg);
                Assert.Equal(MetricStatus.Unavailable, ferm.CaloriesKcalPer100Ml.Status);
                Assert.Null(ferm.CaloriesKcalPer100Ml.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.CaloriesKcalPer500Ml.Status);
                Assert.Null(ferm.CaloriesKcalPer500Ml.Value);
                Assert.Equal(MetricStatus.Unavailable, ferm.CarbohydratesGPer100Ml.Status);
                Assert.Null(ferm.CarbohydratesGPer100Ml.Value);
            }
        }

        // 1. Partial OG + attenuation only -> no predicted FG, alcohol, calories, real extract or misleading assumptions
        CalculationResult<RecipeSummaryData> partialWithAttenuation =
            this.calculator.CalculateRecipeSummary(
                BuildPartialOgRequest(attenuationPercent: 75.0m)
            );
        AssertNoOgDerivedFermentationMetrics(partialWithAttenuation);
        if (partialWithAttenuation.Data!.FermentationAndAlcohol is { } attFerm)
        {
            Assert.Equal(MetricStatus.Unavailable, attFerm.MeasuredFinalGravitySg.Status);
            Assert.Null(attFerm.MeasuredFinalGravitySg.Value);
        }

        // 2. Partial OG + measured FG (SG above partial numeric OG 1.04616) + attenuation -> preserves measured FG & conversions without comparing to partial OG
        const decimal measuredFgAbovePartialOgSg = 1.050m;
        CalculationResult<RecipeSummaryData> partialWithMeasuredSg =
            this.calculator.CalculateRecipeSummary(
                BuildPartialOgRequest(
                    attenuationPercent: 75.0m,
                    measuredFgSg: measuredFgAbovePartialOgSg
                )
            );
        AssertNoOgDerivedFermentationMetrics(partialWithMeasuredSg);
        FermentationAndAlcoholData sgFerm = Assert.IsType<FermentationAndAlcoholData>(
            partialWithMeasuredSg.Data!.FermentationAndAlcohol
        );
        Assert.Equal(MetricStatus.Calculated, sgFerm.MeasuredFinalGravitySg.Status);
        Assert.Equal(1.05000m, sgFerm.MeasuredFinalGravitySg.Value);
        Assert.Equal(MetricStatus.Calculated, sgFerm.MeasuredFinalGravityBrix.Status);
        Assert.True(sgFerm.MeasuredFinalGravityBrix.Value > 12.0m);
        Assert.Equal(MetricStatus.Calculated, sgFerm.MeasuredFinalGravityPlato.Status);
        Assert.True(sgFerm.MeasuredFinalGravityPlato.Value > 12.0m);

        // 3. Partial OG + measured FG in °Brix (converts to SG above partial numeric OG 1.04616) -> preserves conversions
        CalculationResult<RecipeSummaryData> partialWithMeasuredBrix =
            this.calculator.CalculateRecipeSummary(BuildPartialOgRequest(measuredFgBrix: 13.0m));
        AssertNoOgDerivedFermentationMetrics(partialWithMeasuredBrix);
        FermentationAndAlcoholData brixFerm = Assert.IsType<FermentationAndAlcoholData>(
            partialWithMeasuredBrix.Data!.FermentationAndAlcohol
        );
        Assert.Equal(MetricStatus.Calculated, brixFerm.MeasuredFinalGravityBrix.Status);
        Assert.Equal(13.000m, brixFerm.MeasuredFinalGravityBrix.Value);
        Assert.Equal(MetricStatus.Calculated, brixFerm.MeasuredFinalGravityPlato.Status);
        Assert.Equal(13.000m, brixFerm.MeasuredFinalGravityPlato.Value);
        Assert.Equal(MetricStatus.Calculated, brixFerm.MeasuredFinalGravitySg.Status);
        Assert.True(brixFerm.MeasuredFinalGravitySg.Value > 1.04616m);

        // 4. Independent attenuation and FG validation still enforced when OG is partial
        CalculationResult<RecipeSummaryData> badAttenuation =
            this.calculator.CalculateRecipeSummary(BuildPartialOgRequest(attenuationPercent: 115m));
        Assert.Equal(CalculationStatus.InvalidInput, badAttenuation.Status);
        Assert.Contains(
            badAttenuation.Errors,
            e =>
                e.Code == DiagnosticCodes.OutOfRangePercentage
                && e.Field == nameof(FermentationAndAlcoholRequest.YeastApparentAttenuationPercent)
        );

        CalculationResult<RecipeSummaryData> badFgSg = this.calculator.CalculateRecipeSummary(
            BuildPartialOgRequest(measuredFgSg: 0.950m)
        );
        Assert.Equal(CalculationStatus.InvalidInput, badFgSg.Status);
        Assert.Contains(
            badFgSg.Errors,
            e =>
                e.Code == DiagnosticCodes.OutOfRangeGravity
                && e.Field == nameof(FermentationAndAlcoholRequest.MeasuredFinalGravitySg)
        );

        CalculationResult<RecipeSummaryData> conflictingFg = this.calculator.CalculateRecipeSummary(
            BuildPartialOgRequest(measuredFgSg: 1.010m, measuredFgBrix: 10.0m)
        );
        Assert.Equal(CalculationStatus.InvalidInput, conflictingFg.Status);
        Assert.Contains(conflictingFg.Errors, e => e.Code == DiagnosticCodes.ConflictingInputs);

        // 5. Control with complete extract: preserves prediction, measured basis, and rejects FG above complete OG
        static RecipeSummaryRequest BuildCompleteOgRequest(
            decimal? attenuationPercent = null,
            decimal? measuredFgSg = null
        ) =>
            new(
                TargetVolumeMl: 20000m,
                Fermentables:
                [
                    new FermentableInput(
                        "pale",
                        "Pale Malt",
                        4000m,
                        80.0m,
                        ExtractBasis.AsIs,
                        null,
                        5.0m,
                        true
                    ),
                    new FermentableInput(
                        "adjunct",
                        "Known Adjunct",
                        1000m,
                        75.0m,
                        ExtractBasis.AsIs,
                        null,
                        20.0m,
                        true
                    ),
                ],
                HopAdditions:
                [
                    new HopAdditionInput(
                        "h1",
                        "Magnum",
                        30m,
                        12.0m,
                        TimeSpan.FromMinutes(60),
                        HopForm.WholeLeaf
                    ),
                ],
                EfficiencyPercent: 75.0m,
                EfficiencyBasis: EfficiencyBasis.IntoFermenter,
                EfficiencySource: AssumptionSource.ExplicitInput,
                BoilGravitySg: 1.050m,
                YeastApparentAttenuationPercent: attenuationPercent,
                MeasuredFinalGravitySg: measuredFgSg
            );

        CalculationResult<RecipeSummaryData> completePredicted =
            this.calculator.CalculateRecipeSummary(
                BuildCompleteOgRequest(attenuationPercent: 75.0m)
            );
        Assert.Equal(CalculationStatus.Success, completePredicted.Status);
        Assert.Equal(
            MetricStatus.Calculated,
            completePredicted.Data!.FermentationAndAlcohol!.PredictedFinalGravitySg.Status
        );
        Assert.Equal(
            MetricStatus.Calculated,
            completePredicted.Data.FermentationAndAlcohol.AbvPercent.Status
        );
        Assert.False(completePredicted.Data.FermentationAndAlcohol.IsAlcoholFromMeasuredFg);
        Assert.Contains(completePredicted.Assumptions, a => a.ParameterName == "AbvBasis");

        CalculationResult<RecipeSummaryData> completeMeasured =
            this.calculator.CalculateRecipeSummary(
                BuildCompleteOgRequest(attenuationPercent: 75.0m, measuredFgSg: 1.015m)
            );
        Assert.Equal(CalculationStatus.Success, completeMeasured.Status);
        Assert.Equal(
            MetricStatus.Calculated,
            completeMeasured.Data!.FermentationAndAlcohol!.MeasuredFinalGravitySg.Status
        );
        Assert.Equal(
            MetricStatus.Calculated,
            completeMeasured.Data.FermentationAndAlcohol.AbvPercent.Status
        );
        Assert.True(completeMeasured.Data.FermentationAndAlcohol.IsAlcoholFromMeasuredFg);

        CalculationResult<RecipeSummaryData> completeFgAboveOg =
            this.calculator.CalculateRecipeSummary(BuildCompleteOgRequest(measuredFgSg: 1.070m));
        Assert.Equal(CalculationStatus.InvalidInput, completeFgAboveOg.Status);
        Assert.Contains(
            completeFgAboveOg.Errors,
            e => e.Code == DiagnosticCodes.FinalGravityExceedsOriginalGravity
        );
    }
}
