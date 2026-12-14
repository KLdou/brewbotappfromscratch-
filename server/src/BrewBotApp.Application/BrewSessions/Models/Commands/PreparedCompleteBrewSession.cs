namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedCompleteBrewSession(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<Guid> ReleaseEquipmentUseIds,
    string? Notes
);
