using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanReservationItem(
    Guid ReservationId,
    Guid PlanRevisionId,
    Guid PlanIngredientId,
    string IngredientName,
    IngredientIdentity Identity,
    string? CanonicalName,
    Guid? InventoryItemId,
    string? PackageOriginalName,
    decimal RequiredAmount,
    decimal FulfilledAmount,
    decimal ReservedAmount,
    decimal DeficitAmount,
    string RequiredUnit,
    string Status,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion,
    IReadOnlyList<BrewPlanReservationEventItem> Events
);
