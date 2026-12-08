using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterSaltCalculationResult(
    Guid? WaterProfileId,
    string? WaterProfileName,
    Guid? BeerStyleId,
    string? BeerStyleCode,
    string? BeerStyleName,
    WaterStage Stage,
    decimal WaterVolumeMl,
    bool InventoryStockApplied,
    IReadOnlyList<WaterSaltInventoryAvailability> InventoryAvailability,
    IReadOnlyList<WaterSaltInventoryIssue> InventoryIssues,
    CalculationResult<SaltDosageSolverData> Calculation
);
