using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanIngredientCoverageLine(
    Guid PlanIngredientId,
    int Position,
    string OriginalName,
    IngredientIdentity Identity,
    string? CanonicalName,
    Guid? UnmappedPackageId,
    string Stage,
    string StockMode,
    decimal RequiredAmount,
    string Unit,
    decimal TotalPhysicalAmount,
    decimal ReservedByThisPlanAmount,
    decimal FulfilledByThisPlanAmount,
    decimal ReservedByOtherPlansAmount,
    decimal FreeStockAmount,
    decimal ShortfallAmount,
    decimal PhysicalBackingShortfallAmount,
    Guid? ReservationId,
    string? ReservationStatus,
    Guid? ReservationInventoryItemId,
    string CoverageStatus
);
