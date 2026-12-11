namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanCoverageQuery(
    Guid BrewPlanId,
    Guid? RevisionId = null,
    bool IncludeArchived = false
);
