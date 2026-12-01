using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Carbonation;

public interface ICarbonationCalculator
{
    CalculationResult<PrimingSugarData> CalculatePrimingSugar(PrimingSugarRequest request);

    CalculationResult<SpeiseKraeusenData> CalculateSpeiseOrKraeusen(SpeiseKraeusenRequest request);

    CalculationResult<ForcedCarbonationPressureData> CalculateForcedCarbonationPressure(
        ForcedCarbonationPressureRequest request
    );

    CalculationResult<Co2FromPressureData> CalculateCo2VolumesFromPressure(
        Co2FromPressureRequest request
    );
}
