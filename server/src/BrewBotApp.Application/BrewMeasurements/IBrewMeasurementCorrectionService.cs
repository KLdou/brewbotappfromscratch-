using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewMeasurementCorrectionService
{
    BrewMeasurementCorrectionOutcome ComputeCorrection(
        BrewMeasurementCorrectionInput target,
        BrewMeasurementCorrectionInput? selectedOg = null
    );
}
