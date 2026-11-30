namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanResourceContext(
    Guid PlanId,
    Guid RevisionId,
    int RevisionNumber,
    Guid PlanSourceRecipeVersionId,
    Guid RevisionSourceRecipeVersionId,
    bool IsCurrent,
    bool IsFrozen
);
