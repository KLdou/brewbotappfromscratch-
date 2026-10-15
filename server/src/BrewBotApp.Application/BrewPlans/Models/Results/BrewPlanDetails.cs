namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanDetails(
    BrewPlanMetadata Metadata,
    BrewPlanRevisionSummary Revision,
    bool IsCurrent,
    bool IsFrozen,
    IReadOnlyList<BrewPlanIngredient> Ingredients,
    IReadOnlyList<BrewPlanStep> Steps,
    BrewPlanSessionReference? SessionReference
);
