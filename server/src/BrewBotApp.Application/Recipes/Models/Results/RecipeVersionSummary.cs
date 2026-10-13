namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeVersionSummary(
    Guid VersionId,
    Guid RecipeId,
    int RevisionNumber,
    string NameSnapshot,
    Guid? ParentVersionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset AcceptedAt,
    RecipeBeerStyle? BeerStyle,
    RecipeTargets Targets,
    Guid? CalculationPolicyId
);
