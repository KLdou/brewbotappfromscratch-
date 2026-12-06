using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Filters;

public sealed record InventoryFreshnessFilter(
    IReadOnlyList<IngredientIdentity>? Ingredients,
    DateOnly AsOfDate,
    DateOnly ExpiringCutoffDate,
    bool IncludeExpired,
    bool IncludeExpiringSoon,
    bool IncludeOpen,
    bool IncludeMilled,
    bool IncludeEmpty,
    bool IncludeArchived,
    int Offset,
    int Limit
);
