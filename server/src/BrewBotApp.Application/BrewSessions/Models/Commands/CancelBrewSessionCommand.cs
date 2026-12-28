namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record CancelBrewSessionCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    bool ConfirmCancellation = false,
    DateTimeOffset? CancelledAt = null,
    string? Reason = null,
    string? Notes = null,
    string? ConfirmedPreviewHash = null
);
