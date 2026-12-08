namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record MeasurementDeviceDetailsQuery(
    Guid MeasurementDeviceId,
    bool IncludeArchived = false
);
