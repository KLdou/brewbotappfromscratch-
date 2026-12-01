using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Water;

public interface IWaterChemistryCalculator
{
    CalculationResult<WaterAdjustmentData> CalculateWaterAdjustment(WaterAdjustmentRequest request);

    CalculationResult<SaltDosageSolverData> SolveSaltAdditionsForTargetRange(
        SaltDosageSolverRequest request
    );

    CalculationResult<WaterStyleEvaluationData> EvaluateWaterProfileAgainstTarget(
        WaterStyleEvaluationRequest request
    );

    CalculationResult<MashPhPredictionData> PredictMashPh(MashPhPredictionRequest request);

    CalculationResult<MashPhCorrectionData> CalculateMashPhCorrection(
        MashPhCorrectionRequest request
    );
}
