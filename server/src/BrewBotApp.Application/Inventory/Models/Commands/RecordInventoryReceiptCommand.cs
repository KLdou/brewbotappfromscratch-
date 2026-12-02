namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record RecordInventoryReceiptCommand(
    string IdempotencyKey,
    string OriginalName,
    decimal Amount,
    string Unit,
    Guid? CanonicalIngredientId = null,
    string? IngredientKind = null,
    DateOnly? PurchasedOn = null
);
