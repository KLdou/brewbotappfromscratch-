namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementWriteResult(
    Guid BrewSessionId,
    Guid MeasurementId,
    long SessionConcurrencyVersion,
    bool Committed,
    bool WasReplayed,
    Guid? OperationId,
    Guid? RevisionId,
    int? RevisionNumber,
    DateTimeOffset? CommittedAt,
    BrewObservationSnapshot Observation,
    BrewMeasurementChangePreview? Preview
);
