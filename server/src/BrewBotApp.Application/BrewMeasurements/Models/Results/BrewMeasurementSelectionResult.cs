namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementSelectionResult(
    Guid BrewSessionId,
    long SessionConcurrencyVersion,
    string Role,
    string Action,
    Guid MeasurementId,
    Guid RevisionId,
    bool Committed,
    bool WasReplayed,
    Guid? OperationId,
    DateTimeOffset? CommittedAt,
    BrewMeasurementSelectionSnapshot? PreviousSelection,
    BrewMeasurementSelectionSnapshot? CurrentSelection,
    IReadOnlyList<BrewMeasurementCorrection> Corrections,
    BrewMeasurementSelectionPreview? Preview
);
