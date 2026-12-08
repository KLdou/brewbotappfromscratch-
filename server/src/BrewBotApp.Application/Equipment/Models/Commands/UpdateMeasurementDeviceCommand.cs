namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record UpdateMeasurementDeviceCommand(
    string IdempotencyKey,
    Guid MeasurementDeviceId,
    long ExpectedConcurrencyVersion,
    EquipmentFieldPatch<string> Kind = default,
    EquipmentFieldPatch<decimal?> RawOffset = default,
    EquipmentFieldPatch<string> OffsetUnit = default,
    EquipmentFieldPatch<decimal?> CalibrationTemperatureC = default,
    EquipmentFieldPatch<decimal?> WortCorrectionFactor = default,
    EquipmentFieldPatch<string> Notes = default
);
