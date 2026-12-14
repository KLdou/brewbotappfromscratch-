namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementCorrectionResult(
    Guid BrewSessionId,
    long SessionConcurrencyVersion,
    Guid MeasurementId,
    Guid RevisionId,
    bool Committed,
    bool WasReplayed,
    Guid? OperationId,
    DateTimeOffset? CommittedAt,
    IReadOnlyList<BrewMeasurementCorrection> Corrections
);
