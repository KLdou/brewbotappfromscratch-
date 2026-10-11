using BrewBotApp.Application.Inventory.Models.Ingredients;

namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageSummary(
    Guid Id,
    InventoryIngredientReference Ingredient,
    string? CanonicalName,
    string OriginalName,
    decimal CurrentAmount,
    string Unit,
    string PackageState,
    decimal? AlphaAcidPercent,
    DateOnly? OpenedOn,
    DateOnly? BestBefore,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ArchivedAt,
    long ConcurrencyVersion
);
