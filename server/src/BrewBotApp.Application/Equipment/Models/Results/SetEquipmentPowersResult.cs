namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record SetEquipmentPowersResult(
    Guid OperationId,
    Guid EquipmentId,
    long EquipmentConcurrencyVersion,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<EquipmentPower> Powers,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
