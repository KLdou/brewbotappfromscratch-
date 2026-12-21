namespace BrewBotApp.Application.BrewSessions;

public sealed record BrewSessionBoilStepConfirmation(
    Guid UserId,
    string OperationKind,
    string IdempotencyKey,
    Guid BrewSessionId,
    Guid StepId,
    string PreviewHash,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset ConfirmedAtUtc,
    Guid? SourceMessageId,
    byte[]? CallbackDigest
);
