using System;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Yeast;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Yeast;

public sealed class YeastPitchingCalculatorTests
{
    private readonly YeastPitchingCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculatePitchingRate(null!));
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateYeastStarter(null!));
    }

    // Reference: White & Zainasheff (2010): 20 L @ 1.050 SG (12.388 °P) -> Ale 0.75 = 185.81 B, Lager 1.50 = 371.63 B
    [Theory]
    [InlineData(YeastStylePreset.AleStandard, 0.75, 185.81)]
    [InlineData(YeastStylePreset.LagerStandard, 1.50, 371.63)]
    public void CalculatePitchingRate_AleAndLagerPresets_MatchesWhiteReference(
        YeastStylePreset preset,
        double expectedRate,
        double expectedCellsB
    )
    {
        YeastPitchingRequest request = new(
            WortVolumeMl: 20000m,
            OriginalGravitySg: 1.050m,
            StylePreset: preset,
            DryYeastCellsPerGramBillion: 10.0m,
            DryYeastPackMassG: 11.5m
        );

        CalculationResult<YeastPitchingData> result = this.calculator.CalculatePitchingRate(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(
            (decimal)expectedRate,
            result.Data.AppliedPitchRateMillionCellsPerMlPerPlato.Value
        );
        Assert.Equal((decimal)expectedCellsB, result.Data.RequiredCellsBillion.Value);
        Assert.Equal(MetricStatus.Calculated, result.Data.RequiredDryYeastG.Status);
        Assert.Equal(MetricStatus.Calculated, result.Data.RequiredDryPacks.Status);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "yeast_pitch_rate_white" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: Exponential liquid yeast viability (0.79^(days/30)): 30d -> 79.00%, 60d -> 62.41%, 90d -> 49.30%
    [Theory]
    [InlineData(30.0, 79.00)]
    [InlineData(60.0, 62.41)]
    [InlineData(90.0, 49.30)]
    public void CalculatePitchingRate_LiquidYeastAge_ComputesExponentialViability(
        double ageDays,
        double expectedViability
    )
    {
        YeastPitchingRequest request = new(
            WortVolumeMl: 20000m,
            OriginalGravitySg: 1.050m,
            StylePreset: YeastStylePreset.AleStandard,
            LiquidPackInitialCellsBillion: 100.0m,
            LiquidYeastAgeDays: (decimal)ageDays
        );

        CalculationResult<YeastPitchingData> result = this.calculator.CalculatePitchingRate(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal((decimal)expectedViability, result.Data.LiquidYeastViabilityPercent.Value);
        Assert.Equal((decimal)expectedViability, result.Data.ViableCellsPerLiquidPackBillion.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "yeast_viability_exponential" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculatePitchingRate_MissingPitchRateAndPreset_ReturnsUnavailableWithoutHiddenDefault()
    {
        YeastPitchingRequest request = new(
            WortVolumeMl: 20000m,
            OriginalGravitySg: 1.050m,
            PitchRateMillionCellsPerMlPerPlato: null,
            StylePreset: null
        );

        CalculationResult<YeastPitchingData> result = this.calculator.CalculatePitchingRate(
            request
        );

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingPitchRate);
    }

    // Reference: Kai Troester (Braukaiser 2012) stir-plate growth model
    // 100 B viable cells in 2000 ml @ 1.036 SG -> 186.99 g extract, x=0.5348 -> +261.78 B -> 361.78 B (3.62x)
    // 100 B viable cells in 500 ml @ 1.036 SG -> 46.75 g extract, x=2.1392 -> +41.92 B -> 141.92 B (1.42x)
    [Theory]
    [InlineData(2000.0, 186.99, 261.78, 361.78, 3.62, true)]
    [InlineData(500.0, 46.75, 41.92, 141.92, 1.42, false)]
    public void CalculateYeastStarter_StirPlate_MatchesBraukaiserPiecewiseReference(
        double starterVolMl,
        double expectedExtG,
        double expectedNewB,
        double expectedFinalB,
        double expectedFactor,
        bool expectedMeetsTarget
    )
    {
        YeastStarterRequest request = new(
            TargetCellsBillion: 200.0m,
            InitialViableCellsBillion: 100.0m,
            StarterVolumeMl: (decimal)starterVolMl,
            StarterGravitySg: 1.036m,
            AerationMethod: YeastAerationMethod.StirPlate,
            DmeExtractPercent: 95.0m
        );

        CalculationResult<YeastStarterData> result = this.calculator.CalculateYeastStarter(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal((decimal)expectedExtG, result.Data.StarterExtractMassG.Value);
        Assert.Equal((decimal)expectedNewB, result.Data.NewCellsGrownBillion.Value);
        Assert.Equal((decimal)expectedFinalB, result.Data.FinalCellsBillion.Value);
        Assert.Equal((decimal)expectedFactor, result.Data.GrowthFactor.Value);
        Assert.Equal(expectedMeetsTarget, result.Data.MeetsTarget);
        Assert.Equal(MetricStatus.Calculated, result.Data.RequiredDmeMassG.Status);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "yeast_starter_braukaiser" && f.FormulaVersion == "1.0.0"
        );

        if (!expectedMeetsTarget)
        {
            Assert.Contains(
                result.Warnings,
                w => w.Code == DiagnosticCodes.StarterDoesNotMeetTargetWarning
            );
        }
    }

    [Fact]
    public void CalculateYeastStarter_MissingGravityAndAeration_ReturnsUnavailableWithoutHiddenDefaults()
    {
        YeastStarterRequest request = new(
            TargetCellsBillion: 200m,
            InitialViableCellsBillion: 100m,
            StarterVolumeMl: 1500m,
            StarterGravitySg: null,
            AerationMethod: null
        );

        CalculationResult<YeastStarterData> result = this.calculator.CalculateYeastStarter(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingStarterGravity);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingStarterAerationMethod
        );
    }
}
