namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanResourcesQuery(
    Guid BrewPlanId,
    Guid? RevisionId = null,
    bool IncludeArchived = false
);
