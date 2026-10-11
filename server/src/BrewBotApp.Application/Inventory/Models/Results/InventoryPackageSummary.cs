namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageSummary(
    Guid Id,
    Guid? CanonicalIngredientId,
    string? CanonicalName,
    string OriginalName,
    string? IngredientKind,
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
