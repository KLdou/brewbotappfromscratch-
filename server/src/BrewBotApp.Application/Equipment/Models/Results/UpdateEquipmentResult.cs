namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record UpdateEquipmentResult(
    Guid OperationId,
    EquipmentDetails Equipment,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
