namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record CreateMeasurementDeviceCommand(
    string IdempotencyKey,
    string Kind,
    Guid? EquipmentId = null,
    string? Name = null,
    string? OperationalStatus = null,
    string? StatusNote = null,
    string? EquipmentNotes = null,
    decimal? RawOffset = null,
    string? OffsetUnit = null,
    decimal? CalibrationTemperatureC = null,
    decimal? WortCorrectionFactor = null,
    string? Notes = null
);
