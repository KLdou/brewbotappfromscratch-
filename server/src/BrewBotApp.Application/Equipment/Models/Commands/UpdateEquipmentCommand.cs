namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record UpdateEquipmentCommand(
    string IdempotencyKey,
    Guid EquipmentId,
    long ExpectedConcurrencyVersion,
    EquipmentFieldPatch<string> Name = default,
    EquipmentFieldPatch<string> OperationalStatus = default,
    EquipmentFieldPatch<string> StatusNote = default,
    EquipmentFieldPatch<decimal?> CapacityMl = default,
    EquipmentFieldPatch<decimal?> WorkingMinMl = default,
    EquipmentFieldPatch<decimal?> WorkingRecommendedMl = default,
    EquipmentFieldPatch<decimal?> WorkingMaxMl = default,
    EquipmentFieldPatch<decimal?> FermentationMaxMl = default,
    EquipmentFieldPatch<decimal?> BoilOffMlPerHour = default,
    EquipmentFieldPatch<string> Notes = default
);
