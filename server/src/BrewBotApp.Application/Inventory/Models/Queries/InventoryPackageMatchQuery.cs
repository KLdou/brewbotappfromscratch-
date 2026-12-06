namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryPackageMatchQuery(
    Guid CanonicalIngredientId,
    decimal RequiredAmount,
    string Unit,
    DateOnly? AsOfDate = null,
    bool? IncludeSubstitutes = null,
    int MaxSubstitutes = 10,
    InventoryMatchReferenceProperties? ReferenceProperties = null
);
