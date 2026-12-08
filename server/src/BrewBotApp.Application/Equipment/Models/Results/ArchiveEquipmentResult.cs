namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record ArchiveEquipmentResult(
    Guid OperationId,
    Guid EquipmentId,
    string Kind,
    string Name,
    DateTimeOffset ArchivedAt,
    long ConcurrencyVersion,
    IReadOnlyList<EquipmentOccupancySummary> ActiveOccupancies,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
