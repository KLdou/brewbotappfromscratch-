using System;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.MashAndBoil;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.MashAndBoil;

public sealed class MashAndBoilAdjustmentCalculatorTests
{
    private readonly MashAndBoilAdjustmentCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateStrikeWaterTemperature(null!)
        );
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateStepInfusion(null!));
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateWortGravityAdjustment(null!)
        );
    }

    // Reference: John Palmer, How to Brew (metric c_p ratio = 0.41)
    // 5000 g grain @ 20 C, 15000 ml water, target 67 C -> 73.42 C, mash volume 18350 ml
    [Fact]
    public void CalculateStrikeWaterTemperature_PalmerReference_MatchesExpectedStrikeTemp()
    {
        StrikeWaterRequest request = new(
            GrainMassG: 5000m,
            MashWaterMl: 15000m,
            GrainTempC: 20.0m,
            TargetMashTempC: 67.0m
        );

        CalculationResult<StrikeWaterData> result = this.calculator.CalculateStrikeWaterTemperature(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data);
        Assert.Equal(73.42m, result.Data.StrikeWaterTempC.Value);
        Assert.Equal(3.00m, result.Data.WaterToGrainRatioMlPerG.Value);
        Assert.Equal(18350.00m, result.Data.MashTotalVolumeWithGrainMl.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "strike_water_palmer" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: John Palmer step infusion (5000 g grain, 12000 ml water @ 52 C -> 66 C using 100 C water -> 5785.29 ml)
    [Fact]
    public void CalculateStepInfusion_PalmerReference_MatchesExpectedBoilingAdditionVolume()
    {
        StepInfusionRequest request = new(
            GrainMassG: 5000m,
            CurrentMashWaterMl: 12000m,
            CurrentMashTempC: 52.0m,
            TargetMashTempC: 66.0m,
            InfusionWaterTempC: 100.0m
        );

        CalculationResult<StepInfusionData> result = this.calculator.CalculateStepInfusion(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(5785.29m, result.Data.InfusionWaterVolumeMl.Value);
        Assert.Equal(17785.29m, result.Data.NewTotalMashWaterMl.Value);
        Assert.Equal(21135.29m, result.Data.NewMashTotalVolumeWithGrainMl.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "step_infusion_palmer" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateStepInfusion_InfusionNotHotterThanTarget_ReturnsInvalidInput()
    {
        StepInfusionRequest request = new(5000m, 12000m, 52m, 66m, 65m);

        CalculationResult<StepInfusionData> result = this.calculator.CalculateStepInfusion(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InfusionTempNotAboveTarget);
    }

    // Reference: Extract mass balance dilution (20 L @ 1.060 -> 1.050 = +4026.80 ml water -> 24026.80 ml)
    [Fact]
    public void CalculateWortGravityAdjustment_DilutionToLowerTarget_MatchesExtractBalance()
    {
        WortGravityAdjustmentRequest request = new(
            CurrentVolumeMl: 20000m,
            CurrentGravitySg: 1.060m,
            TargetGravitySg: 1.050m
        );

        CalculationResult<WortGravityAdjustmentData> result =
            this.calculator.CalculateWortGravityAdjustment(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(WortAdjustmentAction.DiluteWithWater, result.Data.Action);
        Assert.Equal(4026.80m, result.Data.RequiredDilutionWaterMl.Value);
        Assert.Equal(24026.80m, result.Data.ResultingVolumeMl.Value);
        Assert.Equal(0m, result.Data.RequiredBoilOffMl.Value);
        Assert.Contains(
            result.FormulasUsed,
            f =>
                f.FormulaKey == "wort_dilution_boiloff_extract_balance"
                && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: Concentrate (20 L @ 1.045 -> 1.055):
    //   Scenario A (boil-off): remove 3655.17 ml -> ResultingVolumeAfterBoilOffMl = 16344.83 ml
    //   Scenario B (DME 95% without water loss): exact mass balance m_ext = 574.02 g -> 604.23 g DME, ResultingVolumeAfterExtractAdditionMl = 20354.52 ml
    [Fact]
    public void CalculateWortGravityAdjustment_BoilOffAndDmeBoost_SeparatesVolumesAndMatchesExactMassBalance()
    {
        WortGravityAdjustmentRequest request = new(
            CurrentVolumeMl: 20000m,
            CurrentGravitySg: 1.045m,
            TargetGravitySg: 1.055m,
            BoilOffMlPerHour: 3000m,
            ExtractAdditionYieldPercent: 95.0m
        );

        CalculationResult<WortGravityAdjustmentData> result =
            this.calculator.CalculateWortGravityAdjustment(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(WortAdjustmentAction.BoilOffOrAddExtract, result.Data.Action);
        Assert.Equal(MetricStatus.Unavailable, result.Data.ResultingVolumeMl.Status);
        Assert.Null(result.Data.ResultingVolumeMl.Value);
        Assert.Equal(3655.17m, result.Data.RequiredBoilOffMl.Value);
        Assert.Equal(16344.83m, result.Data.ResultingVolumeAfterBoilOffMl.Value);
        Assert.Equal(604.23m, result.Data.RequiredExtractAdditionG.Value);
        Assert.Equal(20354.52m, result.Data.ResultingVolumeAfterExtractAdditionMl.Value);
        Assert.NotNull(result.Data.RequiredBoilDuration);
    }

    // Reference: Forward boil-off (24 L @ 1.045 minus 4 L = 20 L -> 1.05396 SG)
    [Fact]
    public void CalculateWortGravityAdjustment_ForwardBoilOff_CalculatesResultingGravity()
    {
        WortGravityAdjustmentRequest request = new(
            CurrentVolumeMl: 24000m,
            CurrentGravitySg: 1.045m,
            BoilOffVolumeMl: 4000m
        );

        CalculationResult<WortGravityAdjustmentData> result =
            this.calculator.CalculateWortGravityAdjustment(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(WortAdjustmentAction.ForwardVolumeChange, result.Data.Action);
        Assert.Equal(20000.00m, result.Data.ResultingVolumeMl.Value);
        Assert.Equal(1.05396m, result.Data.ResultingGravitySg.Value);
        Assert.Equal(13.321m, result.Data.ResultingGravityPlato.Value);
    }

    [Fact]
    public void CalculateWortGravityAdjustment_MissingGoal_ReturnsUnavailable()
    {
        WortGravityAdjustmentRequest request = new(
            CurrentVolumeMl: 20000m,
            CurrentGravitySg: 1.050m
        );

        CalculationResult<WortGravityAdjustmentData> result =
            this.calculator.CalculateWortGravityAdjustment(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingAdjustmentGoal);
    }
}
