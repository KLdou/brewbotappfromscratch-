namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record CreateEquipmentResult(
    Guid OperationId,
    EquipmentDetails Equipment,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
