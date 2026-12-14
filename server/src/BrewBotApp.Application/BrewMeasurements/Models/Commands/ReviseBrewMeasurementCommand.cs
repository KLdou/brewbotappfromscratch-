namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record ReviseBrewMeasurementCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    Guid MeasurementId,
    Guid ExpectedCurrentRevisionId,
    BrewObservationInput Observation,
    string? ConfirmedPreviewHash = null
);
