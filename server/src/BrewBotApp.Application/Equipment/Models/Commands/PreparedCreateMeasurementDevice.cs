namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record PreparedCreateMeasurementDevice(
    string IdempotencyKey,
    string RequestHash,
    string Kind,
    Guid? EquipmentId,
    string? Name,
    string? OperationalStatus,
    string? StatusNote,
    string? EquipmentNotes,
    decimal? RawOffset,
    string? OffsetUnit,
    decimal? CalibrationTemperatureC,
    decimal? WortCorrectionFactor,
    string? Notes
);
