namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedStartBrewSession(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedPlanConcurrencyVersion,
    bool ConfirmStartWithShortfalls,
    string? Name,
    DateTimeOffset? StartedAt,
    string? InternalNotes,
    string? PublicNotes
);
