namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record MeasurementDeviceListQuery(
    string? Text = null,
    string? Kind = null,
    string? EquipmentOperationalStatus = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
