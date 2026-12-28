namespace BrewBotApp.Application.BrewSessions;

public sealed record BrewSessionCancellationConfirmation(
    Guid UserId,
    string OperationKind,
    string IdempotencyKey,
    Guid BrewSessionId,
    string PreviewHash,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset ConfirmedAtUtc,
    Guid? SourceMessageId,
    byte[]? CallbackDigest
);
