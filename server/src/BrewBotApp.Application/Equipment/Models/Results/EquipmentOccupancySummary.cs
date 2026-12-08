namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentOccupancySummary(
    Guid EquipmentUseId,
    Guid BrewSessionId,
    Guid BrewPlanId,
    string? BrewSessionName,
    string BrewSessionStatus,
    string Role,
    DateTimeOffset StartedAt
);
