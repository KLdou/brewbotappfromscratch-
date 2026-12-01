using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Measurements;

public interface IMeasurementCorrectionCalculator
{
    CalculationResult<GravityConversionData> ConvertGravity(GravityConversionRequest request);

    CalculationResult<HydrometerCorrectionData> CorrectHydrometerReading(
        HydrometerCorrectionRequest request
    );

    CalculationResult<RefractometerCorrectionData> CorrectRefractometerReading(
        RefractometerCorrectionRequest request
    );
}
