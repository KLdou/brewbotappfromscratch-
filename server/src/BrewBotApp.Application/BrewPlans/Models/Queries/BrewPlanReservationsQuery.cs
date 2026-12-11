namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanReservationsQuery(
    Guid BrewPlanId,
    bool IncludeInactive = true,
    bool IncludeArchivedPlan = false,
    bool IncludeEvents = false
);
