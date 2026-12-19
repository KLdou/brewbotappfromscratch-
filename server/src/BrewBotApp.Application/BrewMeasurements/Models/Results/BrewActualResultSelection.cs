namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultSelection(
    Guid UserId,
    Guid BrewSessionId,
    string Role,
    Guid MeasurementId,
    Guid CurrentRevisionId,
    bool CurrentRevisionIsVoid,
    BrewMeasurementCorrectionInput CurrentRevision,
    IReadOnlyList<BrewMeasurementCorrection> CandidateCorrections,
    Guid? PreviousCalculationCorrectionId = null,
    Guid? OperationCreatedCorrectionId = null
);
