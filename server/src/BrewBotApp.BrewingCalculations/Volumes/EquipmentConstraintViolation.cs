namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record EquipmentConstraintViolation(
    string Code,
    string Checkpoint,
    decimal ActualMl,
    decimal LimitMl,
    decimal DeltaMl,
    string Message
);
