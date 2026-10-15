namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanDetailsQuery(
    Guid BrewPlanId,
    Guid? RevisionId = null,
    bool IncludeArchived = false
);
