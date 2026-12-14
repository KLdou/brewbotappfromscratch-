namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionCancellationUsageItem(
    Guid UsageId,
    Guid CurrentRevisionId,
    Guid? InventoryItemId,
    Guid? CanonicalIngredientId,
    string StockMode,
    string OriginalName,
    decimal Amount,
    string Unit
);
