namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanRevisionSummary(
    Guid RevisionId,
    int RevisionNumber,
    string NameSnapshot,
    Guid SourceRecipeVersionId,
    DateTimeOffset CreatedAt,
    Guid? CalculationPolicyId,
    BrewPlanTargets Targets,
    BrewPlanBeerStyle? BeerStyle
);
