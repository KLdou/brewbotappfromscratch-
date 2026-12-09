namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedUpdateBrewPlanDraft(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    BrewPlanFieldPatch<string> Name,
    BrewPlanFieldPatch<string?> Notes,
    BrewPlanFieldPatch<string> RevisionName,
    BrewPlanFieldPatch<PreparedBrewPlanTargets?> Targets,
    BrewPlanFieldPatch<Guid?> BeerStyleId,
    BrewPlanFieldPatch<Guid?> CalculationPolicyId,
    IReadOnlyList<PreparedBrewPlanIngredient>? Ingredients,
    IReadOnlyList<PreparedBrewPlanStep>? Steps
);
