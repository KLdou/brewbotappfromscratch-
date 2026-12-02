namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record PreparedInventoryReceipt(
    string IdempotencyKey,
    string RequestHash,
    string OriginalName,
    decimal ReceivedAmount,
    string Unit,
    Guid? CanonicalIngredientId,
    string? IngredientKind,
    DateOnly? PurchasedOn
);
