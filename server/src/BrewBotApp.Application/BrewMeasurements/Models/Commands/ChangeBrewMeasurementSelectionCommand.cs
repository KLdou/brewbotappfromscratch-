namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record ChangeBrewMeasurementSelectionCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    string Role,
    string Action,
    Guid MeasurementId,
    Guid ExpectedCurrentRevisionId,
    string? ConfirmedPreviewHash = null
);
