namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record RecalculateBrewActualResultCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion
);
