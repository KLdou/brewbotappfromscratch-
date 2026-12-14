namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionUsageHistoryItem(
    Guid UsageId,
    string StockMode,
    Guid? InventoryItemId,
    Guid? CanonicalIngredientId,
    Guid? PlanIngredientId,
    long ConcurrencyVersion,
    IReadOnlyList<BrewSessionUsageRevisionSummary> Revisions,
    IReadOnlyList<BrewSessionUsageAllocationSummary> LedgerAllocations
);
