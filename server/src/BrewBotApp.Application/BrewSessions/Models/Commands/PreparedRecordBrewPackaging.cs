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
)
{
    public bool RequiresHistoricalPrecisionReplay =>
        Entries?.Any(entry =>
            entry is not null
            && decimal.Round(entry.NominalVolumeMl, 6, MidpointRounding.AwayFromZero)
                != entry.NominalVolumeMl
        )
        ?? false;
}
