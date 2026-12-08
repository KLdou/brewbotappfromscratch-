namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record MeasurementDevicePage(
    BrewBotApp.Application.Equipment.Models.Queries.MeasurementDeviceListQuery Query,
    IReadOnlyList<MeasurementDeviceSummary> Items,
    int TotalRows,
    bool HasMore
);
