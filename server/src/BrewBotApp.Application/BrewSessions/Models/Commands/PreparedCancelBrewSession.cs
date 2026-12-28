namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedCancelBrewSession(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    bool ConfirmCancellation,
    DateTimeOffset? CancelledAt,
    string? Reason,
    string? Notes,
    string? ConfirmedPreviewHash = null
);
