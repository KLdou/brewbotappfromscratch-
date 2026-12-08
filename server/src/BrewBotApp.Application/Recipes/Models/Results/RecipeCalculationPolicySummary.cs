namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeCalculationPolicySummary(
    Guid CalculationPolicyId,
    string Key,
    int RevisionNumber,
    decimal InitialEfficiencyPercent,
    string EfficiencyBasis
);
