using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record WaterSaltCalculationQuery(
    decimal WaterVolumeMl,
    WaterStage Stage = WaterStage.Mash,
    Guid? WaterProfileId = null,
    bool IncludeArchivedProfile = false,
    WaterProfile? SourceProfile = null,
    Guid? BeerStyleId = null,
    bool IncludeInactiveStyle = false,
    TargetWaterProfileRanges? TargetRanges = null,
    IReadOnlyList<SaltType>? AllowedSalts = null,
    IReadOnlyDictionary<SaltType, decimal>? ExplicitMaxSaltMassesG = null,
    bool UseInventoryStock = false,
    bool IncludeExpiredStock = false,
    Guid? ExcludeBrewPlanId = null,
    IReadOnlyList<WaterSaltInventoryBinding>? InventorySaltBindings = null
);
