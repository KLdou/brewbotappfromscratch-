namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record PreparedUpdateEquipment(
    string IdempotencyKey,
    string RequestHash,
    Guid EquipmentId,
    long ExpectedConcurrencyVersion,
    EquipmentFieldPatch<string> Name,
    EquipmentFieldPatch<string> OperationalStatus,
    EquipmentFieldPatch<string> StatusNote,
    EquipmentFieldPatch<decimal?> CapacityMl,
    EquipmentFieldPatch<decimal?> WorkingMinMl,
    EquipmentFieldPatch<decimal?> WorkingRecommendedMl,
    EquipmentFieldPatch<decimal?> WorkingMaxMl,
    EquipmentFieldPatch<decimal?> FermentationMaxMl,
    EquipmentFieldPatch<decimal?> BoilOffMlPerHour,
    EquipmentFieldPatch<string> Notes
);
