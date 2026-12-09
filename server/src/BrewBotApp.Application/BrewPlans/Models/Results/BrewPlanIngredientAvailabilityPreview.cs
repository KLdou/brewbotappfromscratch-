namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanIngredientAvailabilityPreview(
    int Position,
    string OriginalName,
    Guid? CanonicalIngredientId,
    string? CanonicalName,
    decimal RequiredAmount,
    string Unit,
    string StockMode,
    decimal TotalPhysicalAmount,
    decimal ReservedByOtherPlansAmount,
    decimal FreeAmount,
    decimal ShortfallAmount,
    string AvailabilityStatus,
    bool RequiresCanonicalMapping
);
