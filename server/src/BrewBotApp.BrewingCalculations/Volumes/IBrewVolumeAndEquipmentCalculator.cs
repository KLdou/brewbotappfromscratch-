using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Volumes;

public interface IBrewVolumeAndEquipmentCalculator
{
    CalculationResult<BrewVolumeData> CalculateForwardVolumes(ForwardVolumeRequest request);

    CalculationResult<BrewVolumeData> CalculateReverseWaterRequirements(
        ReverseWaterRequest request
    );

    CalculationResult<EquipmentCheckData> CheckEquipmentConstraints(EquipmentCheckRequest request);

    CalculationResult<HeatingTimeData> EstimateHeatingTime(HeatingTimeRequest request);

    CalculationResult<EquipmentPerformanceEstimateData> EstimateEquipmentPerformance(
        EquipmentPerformanceEstimateRequest request
    );
}
