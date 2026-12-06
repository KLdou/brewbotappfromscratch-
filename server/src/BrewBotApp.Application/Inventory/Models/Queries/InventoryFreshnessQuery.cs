using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryFreshnessQuery(
    IReadOnlyList<IngredientIdentity>? Ingredients = null,
    DateOnly? AsOfDate = null,
    int ExpiringWithinDays = 30,
    bool IncludeExpired = true,
    bool IncludeExpiringSoon = true,
    bool IncludeOpen = true,
    bool IncludeMilled = true,
    bool IncludeEmpty = false,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
