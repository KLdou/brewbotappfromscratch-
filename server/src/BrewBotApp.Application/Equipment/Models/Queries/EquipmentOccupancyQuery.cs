namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record EquipmentOccupancyQuery(
    Guid? EquipmentId = null,
    string? Kind = null,
    bool IncludeArchivedEquipment = true,
    int Offset = 0,
    int Limit = 50
);
