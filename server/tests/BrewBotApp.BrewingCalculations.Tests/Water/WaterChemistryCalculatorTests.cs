using System;
using System.Collections.Generic;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Water;

public sealed class WaterChemistryCalculatorTests
{
    private readonly WaterChemistryCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateWaterAdjustment(null!));
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.SolveSaltAdditionsForTargetRange(null!)
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_UnknownSourceProfileNull_ReturnsUnavailableWithUnknownSourceStatus()
    {
        WaterAdjustmentRequest request = new(
            SourceProfile: null,
            MashVolumeMl: 15000m,
            MashSalts: [new SaltAdditionInput(SaltType.Gypsum, 4.0m)]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        Assert.Equal(WaterSourceStatus.UnknownSource, result.Data.SourceStatus);
        Assert.Null(result.Data.Mash);
        Assert.Null(result.Data.Sparge);
        Assert.Null(result.Data.Combined);

        CalculationDiagnostic missing = Assert.Single(result.MissingInputs);
        Assert.Equal(DiagnosticCodes.UnknownWaterSource, missing.Code);
        Assert.Equal(nameof(WaterAdjustmentRequest.SourceProfile), missing.Field);
        Assert.False(string.IsNullOrWhiteSpace(missing.ClarificationHint));
        Assert.False(string.IsNullOrWhiteSpace(missing.RecommendedQuestion));
    }

    [Fact]
    public void CalculateWaterAdjustment_AllNullIonsProfile_TreatedAsUnknownSource()
    {
        WaterAdjustmentRequest request = new(
            SourceProfile: new WaterProfile(),
            MashVolumeMl: 15000m
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(WaterSourceStatus.UnknownSource, result.Data.SourceStatus);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.UnknownWaterSource);
    }

    // Reference: IUPAC stoichiometry — 4 g Gypsum + 2 g CaCl2*2H2O in 20 L RO water -> Ca=73.82, SO4=111.59, Cl=48.23, SO4:Cl=2.31
    [Fact]
    public void CalculateWaterAdjustment_RoWaterWithGypsumAndCalciumChloride_MatchesStoichiometryReference()
    {
        WaterProfile roWater = new(0m, 0m, 0m, 0m, 0m, 0m);
        WaterAdjustmentRequest request = new(
            SourceProfile: roWater,
            MashVolumeMl: 20000m,
            MashSalts:
            [
                new SaltAdditionInput(SaltType.Gypsum, 4.0m),
                new SaltAdditionInput(SaltType.CalciumChlorideDihydrate, 2.0m),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(WaterSourceStatus.Known, result.Data.SourceStatus);
        Assert.Null(result.Data.Sparge);
        Assert.Null(result.Data.Combined);

        WaterStageResult mash = result.Data.Mash;
        Assert.Equal(73.82m, mash.CaPpm.Value);
        Assert.Equal(0.00m, mash.MgPpm.Value);
        Assert.Equal(0.00m, mash.NaPpm.Value);
        Assert.Equal(48.23m, mash.ClPpm.Value);
        Assert.Equal(111.59m, mash.So4Ppm.Value);
        Assert.Equal(0.00m, mash.Hco3Ppm.Value);
        Assert.Equal(2.31m, mash.SulfateToChlorideRatio.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "water_salt_stoichiometry" && f.FormulaVersion == "1.0.0"
        );
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "kolbach_residual_alkalinity" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: Paul Kolbach (1953) Residual Alkalinity — Ca=70, Mg=17, HCO3=122.034 -> Alk=100.09, RA=40.09, Hardness=244.80
    [Fact]
    public void CalculateWaterAdjustment_KolbachResidualAlkalinityReference_MatchesExpectedValues()
    {
        WaterProfile source = new(70m, 17m, 10m, 25m, 50m, 122.034m);
        WaterAdjustmentRequest request = new(SourceProfile: source, MashVolumeMl: 15000m);

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(100.09m, result.Data.Mash.AlkalinityPpmAsCaCo3.Value);
        Assert.Equal(40.09m, result.Data.Mash.ResidualAlkalinityPpmAsCaCo3.Value);
        Assert.Equal(244.80m, result.Data.Mash.TotalHardnessPpmAsCaCo3.Value);
        Assert.Equal(2.00m, result.Data.Mash.SulfateToChlorideRatio.Value);
    }

    // Reference: Separate Mash (15 L + salts + 2 ml 88% Lactic) and Sparge (15 L + 1 ml 88% Lactic) -> Combined (30 L)
    [Fact]
    public void CalculateWaterAdjustment_SeparateMashAndSpargeWithLacticAcid_ComputesStagesAndCombinedProfile()
    {
        WaterProfile source = new(40m, 10m, 15m, 20m, 30m, 122.034m);
        WaterAdjustmentRequest request = new(
            SourceProfile: source,
            MashVolumeMl: 15000m,
            MashSalts:
            [
                new SaltAdditionInput(SaltType.Gypsum, 3.0m),
                new SaltAdditionInput(SaltType.CalciumChlorideDihydrate, 1.5m),
            ],
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 2.0m,
                    ConcentrationPercent: 88.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.20568m
                ),
            ],
            SpargeVolumeMl: 15000m,
            SpargeAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 1.0m,
                    ConcentrationPercent: 88.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.20568m
                ),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data?.Mash);
        Assert.NotNull(result.Data.Sparge);
        Assert.NotNull(result.Data.Combined);

        Assert.Equal(113.82m, result.Data.Mash.CaPpm.Value);
        Assert.Equal(68.23m, result.Data.Mash.ClPpm.Value);
        Assert.Equal(141.59m, result.Data.Mash.So4Ppm.Value);
        Assert.Equal(28.89m, result.Data.Mash.Hco3Ppm.Value);
        Assert.Equal(23.70m, result.Data.Mash.AlkalinityPpmAsCaCo3.Value);
        Assert.Equal(-63.48m, result.Data.Mash.ResidualAlkalinityPpmAsCaCo3.Value);
        Assert.Equal(2.08m, result.Data.Mash.SulfateToChlorideRatio.Value);

        Assert.Equal(40.00m, result.Data.Sparge.CaPpm.Value);
        Assert.Equal(75.46m, result.Data.Sparge.Hco3Ppm.Value);
        Assert.Equal(61.89m, result.Data.Sparge.AlkalinityPpmAsCaCo3.Value);
        Assert.Equal(27.44m, result.Data.Sparge.ResidualAlkalinityPpmAsCaCo3.Value);

        Assert.Equal(30000.00m, result.Data.Combined.VolumeMl);
        Assert.Equal(76.91m, result.Data.Combined.CaPpm.Value);
        Assert.Equal(44.12m, result.Data.Combined.ClPpm.Value);
        Assert.Equal(85.79m, result.Data.Combined.So4Ppm.Value);
        Assert.Equal(52.18m, result.Data.Combined.Hco3Ppm.Value);
        Assert.Equal(-18.02m, result.Data.Combined.ResidualAlkalinityPpmAsCaCo3.Value);
        Assert.Equal(1.94m, result.Data.Combined.SulfateToChlorideRatio.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "water_acid_alkalinity" && f.FormulaVersion == "2.0.0"
        );
    }

    // Reference: Phosphoric 10% (5 ml in 20 L -> -16.66 ppm HCO3), H2SO4 10% (2 ml -> +10.46 ppm SO4), HCl 10% (2 ml -> +10.19 ppm Cl)
    [Fact]
    public void CalculateWaterAdjustment_PhosphoricSulfuricAndHydrochloricAcids_AddsExpectedAnionsAndNeutralizesHco3()
    {
        WaterProfile source = new(50m, 10m, 10m, 20m, 30m, 150m);
        WaterAdjustmentRequest request = new(
            SourceProfile: source,
            MashVolumeMl: 20000m,
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Phosphoric,
                    VolumeMl: 5.0m,
                    ConcentrationPercent: 10.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.0546m
                ),
                new AcidAdditionInput(
                    AcidType.Sulfuric,
                    VolumeMl: 2.0m,
                    ConcentrationPercent: 10.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.0680m
                ),
                new AcidAdditionInput(
                    AcidType.Hydrochloric,
                    VolumeMl: 2.0m,
                    ConcentrationPercent: 10.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.0480m
                ),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(40.46m, result.Data.Mash.So4Ppm.Value);
        Assert.Equal(30.19m, result.Data.Mash.ClPpm.Value);
        Assert.InRange(result.Data.Mash.Hco3Ppm.Value!.Value, 102m, 104m);
    }

    [Fact]
    public void CalculateWaterAdjustment_ExcessiveAcidChalkAndZeroChloride_EmitsStructuredWarnings()
    {
        WaterProfile lowAlkZeroCl = new(20m, 5m, 5m, 0m, 30m, 20m);
        WaterAdjustmentRequest request = new(
            SourceProfile: lowAlkZeroCl,
            MashVolumeMl: 10000m,
            MashSalts: [new SaltAdditionInput(SaltType.Chalk, 0.5m)],
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 5.0m,
                    ConcentrationPercent: 88.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.20568m
                ),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(0.00m, result.Data.Mash.Hco3Ppm.Value);
        Assert.True(result.Data.Mash.AlkalinityPpmAsCaCo3.Value < 0m);
        Assert.Null(result.Data.Mash.SulfateToChlorideRatio.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.Mash.SulfateToChlorideRatio.Status);

        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.ChalkLowSolubilityWarning);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.ExcessiveAcidNeutralizationWarning
        );
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.ZeroChlorideForRatioWarning
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_PartialSourceProfileAndMissingAcidConcentration_ReturnsPartialWithoutHiddenZeros()
    {
        WaterProfile partialSource = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: null,
            ClPpm: 25m,
            So4Ppm: 50m,
            Hco3Ppm: 100m
        );
        WaterAdjustmentRequest request = new(
            SourceProfile: partialSource,
            MashVolumeMl: 20000m,
            MashSalts: [new SaltAdditionInput(SaltType.Gypsum, 2.0m)],
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 2.0m,
                    ConcentrationPercent: null,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.20568m
                ),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(WaterSourceStatus.PartialSource, result.Data.SourceStatus);

        // Independent ions are still calculated accurately
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.CaPpm.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.So4Ppm.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.SulfateToChlorideRatio.Status);

        // Missing Na and incomplete acid -> Na, HCO3, Alk, RA unavailable
        Assert.Equal(MetricStatus.Unavailable, result.Data.Mash.NaPpm.Status);
        Assert.Equal(MetricStatus.Unavailable, result.Data.Mash.Hco3Ppm.Status);
        Assert.Equal(
            MetricStatus.Unavailable,
            result.Data.Mash.ResidualAlkalinityPpmAsCaCo3.Status
        );

        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == DiagnosticCodes.MissingWaterIon
                && m.Field.Contains("NaPpm", StringComparison.Ordinal)
        );
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingAcidConcentration
        );
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_WestCoastIpaFromRoWater_SatisfiesAllRangesDeterministically()
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(
                CaPpm: new IonRange(100m, 150m),
                MgPpm: new IonRange(5m, 15m),
                ClPpm: new IonRange(40m, 60m),
                So4Ppm: new IonRange(200m, 260m)
            ),
            AllowedSalts: [SaltType.Gypsum, SaltType.CalciumChlorideDihydrate, SaltType.EpsomSalt]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data?.ResultingStage);
        Assert.True(result.Data.AllTargetsSatisfied);

        WaterStageResult stage = result.Data.ResultingStage;
        Assert.InRange(stage.CaPpm.Value!.Value, 100m, 150m);
        Assert.InRange(stage.MgPpm.Value!.Value, 5m, 15m);
        Assert.InRange(stage.ClPpm.Value!.Value, 40m, 60m);
        Assert.InRange(stage.So4Ppm.Value!.Value, 200m, 260m);

        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.Gypsum && d.MassG == 7.21m
        );
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.CalciumChlorideDihydrate && d.MassG == 2.12m
        );
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.EpsomSalt && d.MassG == 1.86m
        );
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "water_salt_nnls_solver" && f.FormulaVersion == "1.1.0"
        );
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_RoundTripGypsumAndCaCl2_RecoversExact4gAnd2g()
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(
                CaPpm: new IonRange(73m, 75m),
                ClPpm: new IonRange(47m, 49m),
                So4Ppm: new IonRange(110m, 113m)
            ),
            AllowedSalts: [SaltType.Gypsum, SaltType.CalciumChlorideDihydrate]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.AllTargetsSatisfied);
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.Gypsum && d.MassG == 4.00m
        );
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.CalciumChlorideDihydrate && d.MassG == 2.00m
        );
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_UnknownSource_ReturnsUnavailableWithUnknownWaterSource()
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: null,
            TargetRanges: new TargetWaterProfileRanges(CaPpm: new IonRange(50m, 100m)),
            AllowedSalts: [SaltType.Gypsum]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(WaterSourceStatus.UnknownSource, result.Data.SourceStatus);
        Assert.False(result.Data.AllTargetsSatisfied);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.UnknownWaterSource);
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_SourceExceedsMaxAndMissingSaltForCl_ReturnsPartialWithInfeasibleWarnings()
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(120m, 10m, 10m, 0m, 20m, 100m),
            TargetRanges: new TargetWaterProfileRanges(
                CaPpm: new IonRange(50m, 80m),
                ClPpm: new IonRange(50m, 70m),
                So4Ppm: new IonRange(100m, 150m)
            ),
            AllowedSalts: [SaltType.Gypsum]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.AllTargetsSatisfied);
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.TargetIonRangeBelowSource);
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.TargetIonRangesInfeasible);
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_InvalidIonRange_ReturnsInvalidInput()
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(CaPpm: new IonRange(150m, 100m)),
            AllowedSalts: [SaltType.Gypsum]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIonRange);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(120.0)]
    public void CalculateWaterAdjustment_ZeroAmountAcidWithInvalidConcentration_ReturnsInvalidInput(
        double invalidConcDouble
    )
    {
        decimal invalidConc = (decimal)invalidConcDouble;
        WaterAdjustmentRequest request = new(
            SourceProfile: new WaterProfile(50m, 10m, 10m, 20m, 30m, 100m),
            MashVolumeMl: 20000m,
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 0m,
                    ConcentrationPercent: invalidConc
                ),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.OutOfRangePercentage);
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_BoundaryRoundingMatchesDisplayedStageValues()
    {
        // 1.00 g Gypsum in 20000 ml RO yields raw Ca = 11.639 ppm -> displayed as 11.64 ppm.
        // Target [11.64, 11.64] must be marked satisfied consistently with the displayed 0.01 ppm value.
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(CaPpm: new IonRange(11.64m, 11.64m)),
            AllowedSalts: [SaltType.Gypsum]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        CalculationDiagnostic warning = Assert.Single(result.Warnings);
        Assert.Equal(DiagnosticCodes.ZeroChlorideForRatioWarning, warning.Code);
        Assert.DoesNotContain(
            result.Warnings,
            w => w.Code == DiagnosticCodes.TargetIonRangesInfeasible
        );
        Assert.NotNull(result.Data?.ResultingStage);
        Assert.Equal(11.64m, result.Data.ResultingStage.CaPpm.Value);
        Assert.True(result.Data.AllTargetsSatisfied);
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.Gypsum && d.MassG == 1.00m
        );
    }

    // Reference: Exact Henderson-Hasselbalch dissociation of citric acid at pH 5.4 (1.901 eq/mol, MW 192.124)
    // 2 g anhydrous citric acid in 20 L water (150 ppm HCO3) -> -60.37 ppm HCO3 -> 89.63 ppm HCO3
    [Fact]
    public void CalculateWaterAdjustment_CitricAcid_MatchesExactPh54HendersonHasselbalchEquivalents()
    {
        WaterProfile source = new(50m, 10m, 10m, 20m, 30m, 150m);
        WaterAdjustmentRequest request = new(
            SourceProfile: source,
            MashVolumeMl: 20000m,
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Citric,
                    MassG: 2.0m,
                    ConcentrationPercent: 100.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction
                ),
            ]
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(89.63m, result.Data.Mash.Hco3Ppm.Value);
    }

    // Reference: Kai Troester / MpH Water Calculator (2012)
    // 5 kg Pilsner (DI pH 5.75, B=45 mEq/(kg*pH)) in 15 L water (Ca=70, Mg=17, HCO3=122.034 -> RA=40.09) -> pH=5.80 (+0.053 shift)
    [Fact]
    public void PredictMashPh_PilsnerAndAlkalineWater_MatchesTroesterMphReferenceAndEmitsHighPhWarning()
    {
        WaterProfile source = new(70m, 17m, 10m, 25m, 50m, 122.034m);
        MashPhPredictionRequest request = new(
            SourceProfile: source,
            MashVolumeMl: 15000m,
            Grains: [new MashGrainPhInput("pils", "Pilsner Malt", 5000m, 5.75m, 45.0m)]
        );

        CalculationResult<MashPhPredictionData> result = this.calculator.PredictMashPh(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(5.75m, result.Data.DistilledWaterMashPh.Value);
        Assert.Equal(0.053m, result.Data.WaterAlkalinityShiftPh.Value);
        Assert.Equal(5.80m, result.Data.PredictedMashPhRoomTemp.Value);
        Assert.Equal(225.00m, result.Data.TotalGrainBufferingMeqPerPh.Value);
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.OutOfRangeMashPhWarning);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "troester_mph_mash_ph" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void PredictMashPh_MissingGrainDiPhOrBuffering_ReturnsUnavailableWithoutHiddenDefaults()
    {
        WaterProfile source = new(50m, 10m, 10m, 25m, 50m, 80m);
        MashPhPredictionRequest request = new(
            SourceProfile: source,
            MashVolumeMl: 15000m,
            Grains: [new MashGrainPhInput("pils", "Pilsner Malt", 5000m, null, null)],
            DefaultBufferingCapacityMeqPerKgPerPh: null
        );

        CalculationResult<MashPhPredictionData> result = this.calculator.PredictMashPh(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingGrainDistilledWaterPh && m.TargetId == "pils"
        );
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingGrainBufferingCapacity && m.TargetId == "pils"
        );
    }

    // Reference: 5 kg Pilsner (DI 5.75, B=45) in 15 L RO + 6 ml 88% Lactic -> pH = 5.44 (in target 5.20-5.60)
    // Negative RA is intentional for pale mashes in RO water; must NOT emit ExcessiveAcidNeutralizationWarning.
    [Fact]
    public void PredictMashPh_RoWaterWithLacticAcidInTargetRange_DoesNotEmitExcessiveAcidWarning()
    {
        WaterProfile roWater = new(0m, 0m, 0m, 20m, 20m, 0m);
        MashPhPredictionRequest request = new(
            SourceProfile: roWater,
            MashVolumeMl: 15000m,
            Grains: [new MashGrainPhInput("pils", "Pilsner Malt", 5000m, 5.75m, 45.0m)],
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 6.0m,
                    ConcentrationPercent: 88.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.20568m
                ),
            ]
        );

        CalculationResult<MashPhPredictionData> result = this.calculator.PredictMashPh(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data);
        Assert.Equal(5.44m, result.Data.PredictedMashPhRoomTemp.Value);
        Assert.Equal(-0.305m, result.Data.WaterAlkalinityShiftPh.Value);
        Assert.Contains(
            result.Assumptions,
            a => a.ParameterName == "NegativeWaterAlkalinityInMash"
        );
    }

    [Fact]
    public void PredictMashPh_RoWaterOverAcidifiedBelow520_EmitsOutOfRangeAndExcessiveAcidWarnings()
    {
        WaterProfile roWater = new(0m, 0m, 0m, 20m, 20m, 0m);
        MashPhPredictionRequest request = new(
            SourceProfile: roWater,
            MashVolumeMl: 15000m,
            Grains: [new MashGrainPhInput("pils", "Pilsner Malt", 5000m, 5.75m, 45.0m)],
            MashAcids:
            [
                new AcidAdditionInput(
                    AcidType.Lactic,
                    VolumeMl: 15.0m,
                    ConcentrationPercent: 88.0m,
                    ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                    DensityGPerMl: 1.20568m
                ),
            ]
        );

        CalculationResult<MashPhPredictionData> result = this.calculator.PredictMashPh(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(4.99m, result.Data.PredictedMashPhRoomTemp.Value);
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.OutOfRangeMashPhWarning);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.ExcessiveAcidNeutralizationWarning
        );
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_WithInventoryLimit_UsesCapAndCompensatesWithAlternatives()
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(
                CaPpm: new IonRange(70m, 120m),
                NaPpm: new IonRange(0m, 50m),
                ClPpm: new IonRange(80m, 110m),
                So4Ppm: new IonRange(80m, 130m)
            ),
            AllowedSalts: [SaltType.Gypsum, SaltType.CalciumChlorideDihydrate, SaltType.TableSalt],
            MaxSaltMassesG: new Dictionary<SaltType, decimal>
            {
                [SaltType.CalciumChlorideDihydrate] = 2.0m,
            }
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.ResultingStage);
        Assert.True(result.Data.AllTargetsSatisfied);
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.CalciumChlorideDihydrate && d.MassG == 2.00m
        );
        Assert.Contains(
            result.Data.RecommendedDoses,
            d => d.SaltType == SaltType.TableSalt && d.MassG > 0m
        );
        Assert.NotNull(result.Data.SaltsAtInventoryLimit);
        Assert.Contains(SaltType.CalciumChlorideDihydrate, result.Data.SaltsAtInventoryLimit);
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.SaltInventoryLimitReached);
    }

    [Fact]
    public void SolveSaltAdditionsForTargetRange_ZeroOrTightInventoryMakesTargetInfeasible_ReportsLimitedSaltsAndNegativeCapError()
    {
        SaltDosageSolverRequest infeasibleRequest = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(
                ClPpm: new IonRange(80m, 100m),
                So4Ppm: new IonRange(100m, 120m)
            ),
            AllowedSalts: [SaltType.Gypsum, SaltType.CalciumChlorideDihydrate],
            MaxSaltMassesG: new Dictionary<SaltType, decimal>
            {
                [SaltType.CalciumChlorideDihydrate] = 0m,
            }
        );

        CalculationResult<SaltDosageSolverData> infeasible =
            this.calculator.SolveSaltAdditionsForTargetRange(infeasibleRequest);

        Assert.Equal(CalculationStatus.Partial, infeasible.Status);
        Assert.NotNull(infeasible.Data);
        Assert.False(infeasible.Data.AllTargetsSatisfied);
        Assert.Contains(
            infeasible.Data.RecommendedDoses,
            d => d.SaltType == SaltType.CalciumChlorideDihydrate && d.MassG == 0m
        );
        Assert.Contains(SaltType.CalciumChlorideDihydrate, infeasible.Data.SaltsAtInventoryLimit!);
        Assert.Contains(
            infeasible.Warnings,
            w => w.Code == DiagnosticCodes.TargetIonRangesInfeasible
        );

        SaltDosageSolverRequest negativeCapRequest = infeasibleRequest with
        {
            MaxSaltMassesG = new Dictionary<SaltType, decimal> { [SaltType.Gypsum] = -1.0m },
        };
        CalculationResult<SaltDosageSolverData> invalid =
            this.calculator.SolveSaltAdditionsForTargetRange(negativeCapRequest);
        Assert.Equal(CalculationStatus.InvalidInput, invalid.Status);
        Assert.Contains(invalid.Errors, e => e.Code == DiagnosticCodes.NegativeMass);
    }

    [Theory]
    [InlineData(ChlorideSulfatePreference.Malt, 0.30, 0.75)]
    [InlineData(ChlorideSulfatePreference.Balanced, 0.85, 1.15)]
    [InlineData(ChlorideSulfatePreference.Hop, 1.50, 2.50)]
    public void SolveSaltAdditionsForTargetRange_ChlorideSulfatePreference_SteersRatioInsideHardRanges(
        ChlorideSulfatePreference preference,
        double minExpectedRatio,
        double maxExpectedRatio
    )
    {
        SaltDosageSolverRequest request = new(
            WaterVolumeMl: 20000m,
            SourceProfile: new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            TargetRanges: new TargetWaterProfileRanges(
                CaPpm: new IonRange(60m, 150m),
                ClPpm: new IonRange(40m, 140m),
                So4Ppm: new IonRange(40m, 140m),
                ChlorideSulfatePreference: preference
            ),
            AllowedSalts: [SaltType.Gypsum, SaltType.CalciumChlorideDihydrate]
        );

        CalculationResult<SaltDosageSolverData> result =
            this.calculator.SolveSaltAdditionsForTargetRange(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.ResultingStage);
        Assert.True(result.Data.AllTargetsSatisfied);
        Assert.InRange(
            result.Data.ResultingStage.SulfateToChlorideRatio.Value!.Value,
            (decimal)minExpectedRatio,
            (decimal)maxExpectedRatio
        );
    }

    [Fact]
    public void EvaluateWaterProfileAgainstTarget_EvaluatesIonsAndClSo4Balance()
    {
        WaterStyleEvaluationRequest request = new(
            TargetRanges: new TargetWaterProfileRanges(
                CaPpm: new IonRange(50m, 100m),
                MgPpm: new IonRange(5m, 15m),
                ClPpm: new IonRange(40m, 80m),
                So4Ppm: new IonRange(120m, 200m),
                ChlorideSulfatePreference: ChlorideSulfatePreference.Hop
            ),
            Profile: new WaterProfile(
                CaPpm: 40m,
                MgPpm: 10m,
                NaPpm: 15m,
                ClPpm: 60m,
                So4Ppm: 220m,
                Hco3Ppm: null
            )
        );

        CalculationResult<WaterStyleEvaluationData> result =
            this.calculator.EvaluateWaterProfileAgainstTarget(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.False(result.Data.AllTargetedIonsInRange);
        Assert.Contains(
            result.Data.Ions,
            i =>
                i.IonName == "Ca"
                && i.Status == IonRangeStatus.BelowMin
                && i.DeltaFromRangePpm == -10m
        );
        Assert.Contains(
            result.Data.Ions,
            i =>
                i.IonName == "Mg" && i.Status == IonRangeStatus.InRange && i.DeltaFromRangePpm == 0m
        );
        Assert.Contains(
            result.Data.Ions,
            i =>
                i.IonName == "SO4"
                && i.Status == IonRangeStatus.AboveMax
                && i.DeltaFromRangePpm == 20m
        );
        Assert.Contains(
            result.Data.Ions,
            i => i.IonName == "HCO3" && i.Status == IonRangeStatus.Unknown
        );
        Assert.Equal(ChlorideSulfateBalanceStatus.MatchesPreference, result.Data.BalanceStatus);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "water_profile_style_evaluation" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_IndependentMashAndSpargeSourceProfiles_CalculatesStagesAndOverrideWarning()
    {
        WaterProfile tapWater = new(60m, 10m, 15m, 30m, 40m, 120m);
        WaterProfile roWater = new(0m, 0m, 0m, 0m, 0m, 0m);

        WaterAdjustmentRequest request = new(
            SourceProfile: tapWater,
            MashVolumeMl: 15000m,
            SpargeVolumeMl: 15000m,
            SpargeSourceProfile: roWater
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.NotNull(result.Data.Sparge);
        Assert.NotNull(result.Data.Combined);
        Assert.Equal(60.00m, result.Data.Mash.CaPpm.Value);
        Assert.Equal(0.00m, result.Data.Sparge.CaPpm.Value);
        Assert.Equal(30.00m, result.Data.Combined.CaPpm.Value);
        Assert.Equal(60.00m, result.Data.Combined.Hco3Ppm.Value);
        Assert.Contains(
            result.Warnings,
            w => w.Code == DiagnosticCodes.StageSourceProfileOverridesDefaultWarning
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_KnownMashSourceAndUnknownSpargeSource_ReturnsPartialWithCalculatedMash()
    {
        WaterAdjustmentRequest request = new(
            SourceProfile: null,
            MashVolumeMl: 15000m,
            SpargeVolumeMl: 15000m,
            MashSourceProfile: new WaterProfile(60m, 10m, 15m, 30m, 40m, 120m),
            SpargeSourceProfile: null
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            request
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(WaterSourceStatus.PartialSource, result.Data.SourceStatus);
        Assert.NotNull(result.Data.Mash);
        Assert.Null(result.Data.Sparge);
        Assert.Null(result.Data.Combined);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.UnknownWaterSource);
    }

    // Reference: Inverse Troester/MpH: C=225 mEq/pH, 5.80 -> 5.40 (-0.40 pH = 90 mEq)
    // 88% Lactic -> 9.48 g / 7.86 ml; 100% Citric (1.901 eq/mol) -> 9.10 g; 5.00 -> 5.40 BakingSoda -> 7.56 g (+137.94 ppm Na in 15 L)
    [Fact]
    public void CalculateMashPhCorrection_AcidifyAndAlkalize_MatchesInverseTroesterReference()
    {
        CalculationResult<MashPhCorrectionData> lactic = this.calculator.CalculateMashPhCorrection(
            new MashPhCorrectionRequest(
                MeasuredMashPhRoomTemp: 5.80m,
                TargetMashPhRoomTemp: 5.40m,
                MashVolumeMl: 15000m,
                TotalGrainBufferingMeqPerPh: 225.0m,
                AcidType: AcidType.Lactic,
                AcidConcentrationPercent: 88.0m,
                AcidConcentrationBasis: AcidConcentrationBasis.MassFraction,
                AcidDensityGPerMl: 1.20568m
            )
        );

        Assert.Equal(CalculationStatus.Success, lactic.Status);
        Assert.NotNull(lactic.Data);
        Assert.Equal(MashPhCorrectionDirection.Acidify, lactic.Data.Direction);
        Assert.Equal(90.00m, lactic.Data.RequiredMilliequivalents.Value);
        Assert.Equal(9.48m, lactic.Data.RequiredAcidMassG.Value);
        Assert.Equal(7.86m, lactic.Data.RequiredAcidVolumeMl.Value);
        Assert.Contains(
            lactic.FormulasUsed,
            f => f.FormulaKey == "troester_mph_mash_ph_correction" && f.FormulaVersion == "2.0.0"
        );

        CalculationResult<MashPhCorrectionData> citric = this.calculator.CalculateMashPhCorrection(
            new MashPhCorrectionRequest(
                MeasuredMashPhRoomTemp: 5.80m,
                TargetMashPhRoomTemp: 5.40m,
                MashVolumeMl: 15000m,
                TotalGrainBufferingMeqPerPh: 225.0m,
                AcidType: AcidType.Citric,
                AcidConcentrationPercent: 100.0m,
                AcidConcentrationBasis: AcidConcentrationBasis.MassFraction,
                AcidDensityGPerMl: 1.478m
            )
        );

        Assert.Equal(CalculationStatus.Success, citric.Status);
        Assert.Equal(9.10m, citric.Data!.RequiredAcidMassG.Value);

        CalculationResult<MashPhCorrectionData> bakingSoda =
            this.calculator.CalculateMashPhCorrection(
                new MashPhCorrectionRequest(
                    MeasuredMashPhRoomTemp: 5.00m,
                    TargetMashPhRoomTemp: 5.40m,
                    MashVolumeMl: 15000m,
                    TotalGrainBufferingMeqPerPh: 225.0m,
                    AlkalineSaltType: SaltType.BakingSoda
                )
            );

        Assert.Equal(CalculationStatus.Success, bakingSoda.Status);
        Assert.NotNull(bakingSoda.Data);
        Assert.Equal(MashPhCorrectionDirection.Alkalize, bakingSoda.Data.Direction);
        Assert.Equal(7.56m, bakingSoda.Data.RequiredSaltMassG.Value);
        Assert.Equal(137.94m, bakingSoda.Data.AddedNaPpm.Value);
    }

    [Fact]
    public void CalculateMashPhCorrection_DirectionMismatchMissingTargetAndNoOp_ReturnExpectedDiagnostics()
    {
        CalculationResult<MashPhCorrectionData> mismatch =
            this.calculator.CalculateMashPhCorrection(
                new MashPhCorrectionRequest(
                    MeasuredMashPhRoomTemp: 5.00m,
                    TargetMashPhRoomTemp: 5.40m,
                    MashVolumeMl: 15000m,
                    TotalGrainBufferingMeqPerPh: 225.0m,
                    AcidType: AcidType.Lactic,
                    AcidConcentrationPercent: 88.0m
                )
            );
        Assert.Equal(CalculationStatus.InvalidInput, mismatch.Status);
        Assert.Contains(
            mismatch.Errors,
            e => e.Code == DiagnosticCodes.CorrectionAgentDirectionMismatch
        );

        CalculationResult<MashPhCorrectionData> missingTarget =
            this.calculator.CalculateMashPhCorrection(
                new MashPhCorrectionRequest(
                    MeasuredMashPhRoomTemp: 5.80m,
                    TargetMashPhRoomTemp: null,
                    MashVolumeMl: 15000m,
                    TotalGrainBufferingMeqPerPh: 225.0m
                )
            );
        Assert.Equal(CalculationStatus.Unavailable, missingTarget.Status);
        Assert.Contains(
            missingTarget.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingTargetMashPh
        );

        CalculationResult<MashPhCorrectionData> noOp = this.calculator.CalculateMashPhCorrection(
            new MashPhCorrectionRequest(
                MeasuredMashPhRoomTemp: 5.40m,
                TargetMashPhRoomTemp: 5.40m,
                MashVolumeMl: 15000m,
                TotalGrainBufferingMeqPerPh: 225.0m
            )
        );
        Assert.Equal(CalculationStatus.Success, noOp.Status);
        Assert.Equal(MashPhCorrectionDirection.None, noOp.Data!.Direction);
        Assert.Contains(noOp.Warnings, w => w.Code == DiagnosticCodes.NoAdjustmentNeeded);
    }

    [Fact]
    public void CalculateMashPhCorrection_AllZeroMassGrains_ReturnsInvalidInputWithExplicitDiagnostic()
    {
        MashPhCorrectionRequest request = new(
            MeasuredMashPhRoomTemp: 5.80m,
            TargetMashPhRoomTemp: 5.40m,
            MashVolumeMl: 15000m,
            Grains: [new MashGrainPhInput("pils", "Pilsner Malt", 0m, 5.75m, 45.0m)],
            AcidType: AcidType.Lactic,
            AcidConcentrationPercent: 88.0m
        );

        CalculationResult<MashPhCorrectionData> result = this.calculator.CalculateMashPhCorrection(
            request
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        CalculationDiagnostic error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.EmptyCollection, error.Code);
        Assert.Equal(nameof(MashPhCorrectionRequest.Grains), error.Field);
    }

    [Fact]
    public void CalculateWaterAdjustment_Phosphoric10Percent1MlAnd1200MgWithDensity12_BothYield15242PpmHco3()
    {
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> byVolume = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Phosphoric,
                        VolumeMl: 1.0m,
                        ConcentrationPercent: 10.0m,
                        ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                        DensityGPerMl: 1.2m
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.Success, byVolume.Status);
        Assert.Empty(byVolume.MissingInputs);
        Assert.Equal(152.42m, byVolume.Data!.Mash!.Hco3Ppm.Value);

        CalculationResult<WaterAdjustmentData> byMassWithoutDensity =
            this.calculator.CalculateWaterAdjustment(
                new WaterAdjustmentRequest(
                    SourceProfile: source,
                    MashVolumeMl: 10000m,
                    MashAcids:
                    [
                        new AcidAdditionInput(
                            AcidType.Phosphoric,
                            MassG: 1.2m,
                            ConcentrationPercent: 10.0m,
                            ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                            DensityGPerMl: null
                        ),
                    ]
                )
            );

        Assert.Equal(CalculationStatus.Success, byMassWithoutDensity.Status);
        Assert.Empty(byMassWithoutDensity.MissingInputs);
        Assert.Equal(152.42m, byMassWithoutDensity.Data!.Mash!.Hco3Ppm.Value);

        CalculationResult<WaterAdjustmentData> higherDensity =
            this.calculator.CalculateWaterAdjustment(
                new WaterAdjustmentRequest(
                    SourceProfile: source,
                    MashVolumeMl: 10000m,
                    MashAcids:
                    [
                        new AcidAdditionInput(
                            AcidType.Phosphoric,
                            VolumeMl: 1.0m,
                            ConcentrationPercent: 10.0m,
                            ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                            DensityGPerMl: 1.5m
                        ),
                    ]
                )
            );

        Assert.Equal(CalculationStatus.Success, higherDensity.Status);
        Assert.Equal(150.52m, higherDensity.Data!.Mash!.Hco3Ppm.Value);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.2)]
    public void CalculateWaterAdjustment_ZeroOrNegativeAcidDensity_ReturnsInvalidInputEvenForZeroDose(
        double invalidDensityDouble
    )
    {
        decimal invalidDensity = (decimal)invalidDensityDouble;
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Phosphoric,
                        VolumeMl: 0m,
                        ConcentrationPercent: 10.0m,
                        ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                        DensityGPerMl: invalidDensity
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(
            result.Errors,
            e =>
                e.Code == DiagnosticCodes.NonPositiveDensity
                && e.Field == "MashAcids[0].DensityGPerMl"
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_VolumeDoseMissingDensity_DoesNotApplyCorrelationAndPreservesUnaffectedIons()
    {
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Phosphoric,
                        VolumeMl: 1.0m,
                        ConcentrationPercent: 10.0m,
                        ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                        DensityGPerMl: null
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.CaPpm.Status);
        Assert.Equal(50.00m, result.Data.Mash.CaPpm.Value);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.ClPpm.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.So4Ppm.Status);
        Assert.Equal(MetricStatus.Unavailable, result.Data.Mash.Hco3Ppm.Status);
        Assert.Null(result.Data.Mash.Hco3Ppm.Value);
        Assert.Equal(
            MetricStatus.Unavailable,
            result.Data.Mash.ResidualAlkalinityPpmAsCaCo3.Status
        );
        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == DiagnosticCodes.MissingAcidDensity
                && m.Field == "MashAcids[0].DensityGPerMl"
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData(AcidConcentrationBasis.Unknown)]
    [InlineData(AcidConcentrationBasis.VolumeFraction)]
    public void CalculateWaterAdjustment_AbsentUnknownOrVolumeFractionBasis_MarksAcidEffectUnavailableAndPreservesUnaffectedIons(
        AcidConcentrationBasis? basis
    )
    {
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Phosphoric,
                        VolumeMl: 1.0m,
                        ConcentrationPercent: 10.0m,
                        ConcentrationBasis: basis,
                        DensityGPerMl: 1.2m
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data?.Mash);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.CaPpm.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.ClPpm.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.Mash.So4Ppm.Status);
        Assert.Equal(MetricStatus.Unavailable, result.Data.Mash.Hco3Ppm.Status);
        Assert.Null(result.Data.Mash.Hco3Ppm.Value);

        string expectedCode =
            basis == AcidConcentrationBasis.VolumeFraction
                ? DiagnosticCodes.VolumeFractionRequiresMassEquivalent
                : DiagnosticCodes.MissingAcidConcentrationBasis;
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == expectedCode && m.Field == "MashAcids[0].ConcentrationBasis"
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_VolumeFractionMassDose_NeverFeedsRawVolumeFractionIntoMassFormula()
    {
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Phosphoric,
                        MassG: 1.2m,
                        ConcentrationPercent: 10.0m,
                        ConcentrationBasis: AcidConcentrationBasis.VolumeFraction,
                        DensityGPerMl: null
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Equal(MetricStatus.Unavailable, result.Data!.Mash!.Hco3Ppm.Status);
        Assert.Null(result.Data.Mash.Hco3Ppm.Value);
        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == DiagnosticCodes.VolumeFractionRequiresMassEquivalent
                && m.Field == "MashAcids[0].ConcentrationBasis"
        );
    }

    [Fact]
    public void CalculateWaterAdjustment_KnownZeroAcidDose_StaysZeroWithoutStrengthBasisOrDensity()
    {
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> result = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Phosphoric,
                        VolumeMl: 0m,
                        ConcentrationPercent: null,
                        ConcentrationBasis: null,
                        DensityGPerMl: null
                    ),
                    new AcidAdditionInput(
                        AcidType.Lactic,
                        MassG: 0m,
                        ConcentrationPercent: null,
                        ConcentrationBasis: AcidConcentrationBasis.Unknown,
                        DensityGPerMl: null
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.Equal(160.00m, result.Data!.Mash!.Hco3Ppm.Value);
    }

    [Fact]
    public void CalculateWaterAdjustment_IncompleteSulfuricAndHydrochloricAcids_MarkDependentAnionsUnavailableWhilePreservingUnaffectedIons()
    {
        WaterProfile source = new(
            CaPpm: 50m,
            MgPpm: 10m,
            NaPpm: 10m,
            ClPpm: 20m,
            So4Ppm: 30m,
            Hco3Ppm: 160m
        );

        CalculationResult<WaterAdjustmentData> sulfuricResult =
            this.calculator.CalculateWaterAdjustment(
                new WaterAdjustmentRequest(
                    SourceProfile: source,
                    MashVolumeMl: 10000m,
                    MashAcids:
                    [
                        new AcidAdditionInput(
                            AcidType.Sulfuric,
                            VolumeMl: 1.0m,
                            ConcentrationPercent: 10.0m,
                            ConcentrationBasis: AcidConcentrationBasis.MassFraction,
                            DensityGPerMl: null
                        ),
                    ]
                )
            );

        Assert.Equal(CalculationStatus.Partial, sulfuricResult.Status);
        Assert.Equal(MetricStatus.Calculated, sulfuricResult.Data!.Mash!.CaPpm.Status);
        Assert.Equal(MetricStatus.Calculated, sulfuricResult.Data.Mash.ClPpm.Status);
        Assert.Equal(MetricStatus.Unavailable, sulfuricResult.Data.Mash.So4Ppm.Status);
        Assert.Equal(MetricStatus.Unavailable, sulfuricResult.Data.Mash.Hco3Ppm.Status);
        Assert.Equal(
            MetricStatus.Unavailable,
            sulfuricResult.Data.Mash.SulfateToChlorideRatio.Status
        );

        CalculationResult<WaterAdjustmentData> hclResult = this.calculator.CalculateWaterAdjustment(
            new WaterAdjustmentRequest(
                SourceProfile: source,
                MashVolumeMl: 10000m,
                MashAcids:
                [
                    new AcidAdditionInput(
                        AcidType.Hydrochloric,
                        VolumeMl: 1.0m,
                        ConcentrationPercent: 10.0m,
                        ConcentrationBasis: AcidConcentrationBasis.VolumeFraction,
                        DensityGPerMl: 1.05m
                    ),
                ]
            )
        );

        Assert.Equal(CalculationStatus.Partial, hclResult.Status);
        Assert.Equal(MetricStatus.Calculated, hclResult.Data!.Mash!.CaPpm.Status);
        Assert.Equal(MetricStatus.Calculated, hclResult.Data.Mash.So4Ppm.Status);
        Assert.Equal(MetricStatus.Unavailable, hclResult.Data.Mash.ClPpm.Status);
        Assert.Equal(MetricStatus.Unavailable, hclResult.Data.Mash.Hco3Ppm.Status);
        Assert.Equal(MetricStatus.Unavailable, hclResult.Data.Mash.SulfateToChlorideRatio.Status);
    }

    [Fact]
    public void CalculateMashPhCorrection_MassFractionMissingDensity_ReturnsPartialWithValidGramsUnavailableMlAndDiagnostic()
    {
        CalculationResult<MashPhCorrectionData> result = this.calculator.CalculateMashPhCorrection(
            new MashPhCorrectionRequest(
                MeasuredMashPhRoomTemp: 5.80m,
                TargetMashPhRoomTemp: 5.40m,
                MashVolumeMl: 15000m,
                TotalGrainBufferingMeqPerPh: 225.0m,
                AcidType: AcidType.Lactic,
                AcidConcentrationPercent: 88.0m,
                AcidConcentrationBasis: AcidConcentrationBasis.MassFraction,
                AcidDensityGPerMl: null
            )
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        Assert.Equal(MetricStatus.Calculated, result.Data.RequiredAcidMassG.Status);
        Assert.Equal(9.48m, result.Data.RequiredAcidMassG.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.RequiredAcidVolumeMl.Status);
        Assert.Null(result.Data.RequiredAcidVolumeMl.Value);
        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == DiagnosticCodes.MissingAcidDensity
                && m.Field == nameof(MashPhCorrectionRequest.AcidDensityGPerMl)
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData(AcidConcentrationBasis.Unknown)]
    [InlineData(AcidConcentrationBasis.VolumeFraction)]
    public void CalculateMashPhCorrection_UnknownOrVolumetricBasis_YieldsNoAcidDoseInEitherUnit(
        AcidConcentrationBasis? basis
    )
    {
        CalculationResult<MashPhCorrectionData> result = this.calculator.CalculateMashPhCorrection(
            new MashPhCorrectionRequest(
                MeasuredMashPhRoomTemp: 5.80m,
                TargetMashPhRoomTemp: 5.40m,
                MashVolumeMl: 15000m,
                TotalGrainBufferingMeqPerPh: 225.0m,
                AcidType: AcidType.Lactic,
                AcidConcentrationPercent: 88.0m,
                AcidConcentrationBasis: basis,
                AcidDensityGPerMl: 1.2m
            )
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);
        Assert.Equal(MetricStatus.Unavailable, result.Data.RequiredAcidMassG.Status);
        Assert.Null(result.Data.RequiredAcidMassG.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.RequiredAcidVolumeMl.Status);
        Assert.Null(result.Data.RequiredAcidVolumeMl.Value);

        string expectedCode =
            basis == AcidConcentrationBasis.VolumeFraction
                ? DiagnosticCodes.VolumeFractionRequiresMassEquivalent
                : DiagnosticCodes.MissingAcidConcentrationBasis;
        Assert.Contains(
            result.MissingInputs,
            m =>
                m.Code == expectedCode
                && m.Field == nameof(MashPhCorrectionRequest.AcidConcentrationBasis)
        );
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.2)]
    public void CalculateMashPhCorrection_NonPositiveAcidDensity_ReturnsInvalidInput(
        double invalidDensityDouble
    )
    {
        CalculationResult<MashPhCorrectionData> result = this.calculator.CalculateMashPhCorrection(
            new MashPhCorrectionRequest(
                MeasuredMashPhRoomTemp: 5.80m,
                TargetMashPhRoomTemp: 5.40m,
                MashVolumeMl: 15000m,
                TotalGrainBufferingMeqPerPh: 225.0m,
                AcidType: AcidType.Lactic,
                AcidConcentrationPercent: 88.0m,
                AcidConcentrationBasis: AcidConcentrationBasis.MassFraction,
                AcidDensityGPerMl: (decimal)invalidDensityDouble
            )
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(
            result.Errors,
            e =>
                e.Code == DiagnosticCodes.NonPositiveDensity
                && e.Field == nameof(MashPhCorrectionRequest.AcidDensityGPerMl)
        );
    }
}
