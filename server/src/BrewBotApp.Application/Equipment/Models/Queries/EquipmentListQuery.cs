namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record EquipmentListQuery(
    string? Text = null,
    string? Kind = null,
    string? OperationalStatus = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
