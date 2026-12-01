using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry;

public interface IMashPhCorrectionService
{
    CalculationResult<MashPhCorrectionData> Calculate(
        WaterProfile? sourceProfile,
        MashPhCorrectionRequest request
    );
}
