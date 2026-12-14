namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record CompleteBrewSessionCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    DateTimeOffset? CompletedAt = null,
    IReadOnlyList<Guid>? ReleaseEquipmentUseIds = null,
    string? Notes = null
);
