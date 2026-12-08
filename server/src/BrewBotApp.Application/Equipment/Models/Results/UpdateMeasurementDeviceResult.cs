namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record UpdateMeasurementDeviceResult(
    Guid OperationId,
    MeasurementDeviceDetails Device,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
