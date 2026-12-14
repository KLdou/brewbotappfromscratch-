namespace BrewBotApp.Application.BrewMeasurements;

public sealed record BrewMeasurementConfirmation(
    Guid UserId,
    string OperationKind,
    string IdempotencyKey,
    Guid BrewSessionId,
    Guid MeasurementId,
    string PreviewHash,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset ConfirmedAtUtc,
    Guid? SourceMessageId,
    byte[]? CallbackDigest
);
