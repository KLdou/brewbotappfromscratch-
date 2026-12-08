using BrewBotApp.Application.Equipment.Models.Queries;

namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentOccupancyPage(
    EquipmentOccupancyQuery Query,
    IReadOnlyList<EquipmentOccupancyItem> Items,
    int TotalRows,
    bool HasMore
);
