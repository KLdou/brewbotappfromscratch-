namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanReservationsDetails(
    Guid BrewPlanId,
    string PlanName,
    string PlanStatus,
    Guid CurrentRevisionId,
    IReadOnlyList<BrewPlanReservationItem> Items
);
