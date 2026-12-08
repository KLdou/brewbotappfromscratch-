namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentMatchViolation(
    string Code,
    string Checkpoint,
    decimal ActualValue,
    decimal LimitValue,
    decimal DeltaValue,
    string Unit,
    string Message
);
