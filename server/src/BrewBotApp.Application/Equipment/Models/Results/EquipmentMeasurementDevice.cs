namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentMeasurementDevice(
    Guid MeasurementDeviceId,
    string Kind,
    decimal? RawOffset,
    string? OffsetUnit,
    decimal? CalibrationTemperatureC,
    decimal? WortCorrectionFactor,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion,
    DateTimeOffset? ArchivedAt
);
