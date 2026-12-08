namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record CreateMeasurementDeviceResult(
    Guid OperationId,
    MeasurementDeviceDetails Device,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
