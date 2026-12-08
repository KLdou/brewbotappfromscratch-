namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record ArchiveWaterProfileResult(
    Guid OperationId,
    Guid WaterProfileId,
    string Name,
    DateTimeOffset ArchivedAt,
    long ConcurrencyVersion,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
