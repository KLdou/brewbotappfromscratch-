namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record StartBrewSessionCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedPlanConcurrencyVersion,
    bool ConfirmStartWithShortfalls = false,
    string? Name = null,
    DateTimeOffset? StartedAt = null,
    string? InternalNotes = null,
    string? PublicNotes = null
);
