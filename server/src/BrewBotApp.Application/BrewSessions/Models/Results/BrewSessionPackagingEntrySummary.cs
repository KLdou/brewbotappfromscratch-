namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionPackagingEntrySummary(
    Guid PackagingEntryId,
    string ContainerKind,
    int FilledCount,
    decimal NominalVolumeMl,
    decimal LineTotalVolumeMl,
    DateOnly PackagedOn,
    Guid OperationId,
    DateTimeOffset CreatedAt
);
