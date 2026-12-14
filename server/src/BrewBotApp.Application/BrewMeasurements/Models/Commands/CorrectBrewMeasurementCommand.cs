namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record CorrectBrewMeasurementCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    Guid MeasurementId,
    Guid ExpectedCurrentRevisionId
);
