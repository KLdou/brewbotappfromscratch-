namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultMeasurementInput(
    string Role,
    Guid MeasurementId,
    Guid MeasurementRevisionId,
    Guid? CorrectionId,
    BrewMeasurementCorrectionOutcome CorrectionOutcome
);
