namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentPage(
    BrewBotApp.Application.Equipment.Models.Queries.EquipmentListQuery Query,
    IReadOnlyList<EquipmentSummary> Items,
    int TotalRows,
    bool HasMore
);
