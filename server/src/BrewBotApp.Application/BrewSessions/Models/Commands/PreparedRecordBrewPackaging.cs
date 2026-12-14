namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedRecordBrewPackaging(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    IReadOnlyList<BrewPackagingEntryInput> Entries,
    DateOnly? PackagedOn,
    DateTimeOffset? OccurredAt,
    bool TransitionToPackaging,
    IReadOnlyList<Guid> ReleaseEquipmentUseIds,
    string? Notes
);
