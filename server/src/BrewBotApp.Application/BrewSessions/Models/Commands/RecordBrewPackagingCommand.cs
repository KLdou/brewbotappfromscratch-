namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record RecordBrewPackagingCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    IReadOnlyList<BrewPackagingEntryInput> Entries,
    DateOnly? PackagedOn = null,
    DateTimeOffset? OccurredAt = null,
    bool TransitionToPackaging = true,
    IReadOnlyList<Guid>? ReleaseEquipmentUseIds = null,
    string? Notes = null
);
