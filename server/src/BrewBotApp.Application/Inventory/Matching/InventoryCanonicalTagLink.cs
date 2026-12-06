namespace BrewBotApp.Application.Inventory.Matching;

public sealed record InventoryCanonicalTagLink(
    Guid CanonicalIngredientId,
    string TagKey,
    string TagName
);
