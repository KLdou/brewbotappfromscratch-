namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record RecordBrewMeasurementCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    BrewObservationInput Observation
);
