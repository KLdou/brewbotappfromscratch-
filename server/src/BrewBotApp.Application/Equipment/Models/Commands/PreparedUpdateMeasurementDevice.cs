namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record PreparedUpdateMeasurementDevice(
    string IdempotencyKey,
    string RequestHash,
    Guid MeasurementDeviceId,
    long ExpectedConcurrencyVersion,
    EquipmentFieldPatch<string> Kind,
    EquipmentFieldPatch<decimal?> RawOffset,
    EquipmentFieldPatch<string> OffsetUnit,
    EquipmentFieldPatch<decimal?> CalibrationTemperatureC,
    EquipmentFieldPatch<decimal?> WortCorrectionFactor,
    EquipmentFieldPatch<string> Notes
);
