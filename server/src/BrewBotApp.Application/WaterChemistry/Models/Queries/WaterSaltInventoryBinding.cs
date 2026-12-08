using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record WaterSaltInventoryBinding(
    SaltType SaltType,
    Guid? CanonicalIngredientId = null,
    Guid? InventoryItemId = null
);
