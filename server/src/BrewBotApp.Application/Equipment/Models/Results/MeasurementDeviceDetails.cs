namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record MeasurementDeviceDetails(
    Guid MeasurementDeviceId,
    Guid EquipmentId,
    string EquipmentName,
    string EquipmentKind,
    string EquipmentOperationalStatus,
    string? EquipmentStatusNote,
    string? EquipmentNotes,
    DateTimeOffset EquipmentCreatedAt,
    DateTimeOffset EquipmentUpdatedAt,
    long EquipmentConcurrencyVersion,
    DateTimeOffset? EquipmentArchivedAt,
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
