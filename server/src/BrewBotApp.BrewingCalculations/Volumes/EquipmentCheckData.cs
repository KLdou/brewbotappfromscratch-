using System.Collections.Generic;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record EquipmentCheckData(
    bool IsWithinLimits,
    IReadOnlyList<EquipmentConstraintViolation> Violations
);
