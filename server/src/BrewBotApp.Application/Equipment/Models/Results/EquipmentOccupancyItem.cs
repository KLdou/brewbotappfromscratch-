namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentOccupancyItem(
    Guid EquipmentUseId,
    Guid EquipmentId,
    string EquipmentName,
    string EquipmentKind,
    string OperationalStatus,
    DateTimeOffset? EquipmentArchivedAt,
    Guid BrewSessionId,
    Guid BrewPlanId,
    string? BrewSessionName,
    string BrewSessionStatus,
    string Role,
    DateTimeOffset StartedAt
);
