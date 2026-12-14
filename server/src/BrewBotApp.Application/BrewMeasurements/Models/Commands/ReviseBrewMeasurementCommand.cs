namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record ReviseBrewMeasurementCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    Guid MeasurementId,
    Guid ExpectedCurrentRevisionId,
    BrewObservationReplacement Observation,
    string? ConfirmedPreviewHash = null
);
