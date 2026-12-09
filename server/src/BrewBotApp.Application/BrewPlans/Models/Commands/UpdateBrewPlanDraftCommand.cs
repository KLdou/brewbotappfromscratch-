namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record UpdateBrewPlanDraftCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    BrewPlanFieldPatch<string> Name = default,
    BrewPlanFieldPatch<string?> Notes = default,
    BrewPlanFieldPatch<string> RevisionName = default,
    BrewPlanFieldPatch<BrewPlanTargetsInput?> Targets = default,
    BrewPlanFieldPatch<Guid?> BeerStyleId = default,
    BrewPlanFieldPatch<Guid?> CalculationPolicyId = default,
    IReadOnlyList<BrewPlanIngredientInput>? Ingredients = null,
    IReadOnlyList<BrewPlanStepInput>? Steps = null
);
