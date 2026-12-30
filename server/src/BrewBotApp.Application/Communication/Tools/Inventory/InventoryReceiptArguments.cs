namespace BrewBotApp.Application.Communication.Tools.Inventory;

public sealed record InventoryReceiptArguments(
    string OriginalName,
    decimal Amount,
    string Unit,
    Guid? CanonicalIngredientId = null,
    string? IngredientKind = null,
    DateOnly? PurchasedOn = null
);
