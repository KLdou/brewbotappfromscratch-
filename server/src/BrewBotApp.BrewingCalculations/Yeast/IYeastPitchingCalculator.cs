using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Yeast;

public interface IYeastPitchingCalculator
{
    CalculationResult<YeastPitchingData> CalculatePitchingRate(YeastPitchingRequest request);

    CalculationResult<YeastStarterData> CalculateYeastStarter(YeastStarterRequest request);
}
