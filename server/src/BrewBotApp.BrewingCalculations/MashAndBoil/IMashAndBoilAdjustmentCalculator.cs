using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.MashAndBoil;

public interface IMashAndBoilAdjustmentCalculator
{
    CalculationResult<StrikeWaterData> CalculateStrikeWaterTemperature(StrikeWaterRequest request);

    CalculationResult<StepInfusionData> CalculateStepInfusion(StepInfusionRequest request);

    CalculationResult<WortGravityAdjustmentData> CalculateWortGravityAdjustment(
        WortGravityAdjustmentRequest request
    );
}
