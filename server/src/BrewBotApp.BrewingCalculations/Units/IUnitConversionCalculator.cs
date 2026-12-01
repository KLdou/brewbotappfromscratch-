using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Units;

public interface IUnitConversionCalculator
{
    CalculationResult<TemperatureConversionData> ConvertTemperature(
        TemperatureConversionRequest request
    );

    CalculationResult<VolumeConversionData> ConvertVolume(VolumeConversionRequest request);

    CalculationResult<MassConversionData> ConvertMass(MassConversionRequest request);

    CalculationResult<PressureConversionData> ConvertPressure(PressureConversionRequest request);

    CalculationResult<ColorConversionData> ConvertColor(ColorConversionRequest request);
}
