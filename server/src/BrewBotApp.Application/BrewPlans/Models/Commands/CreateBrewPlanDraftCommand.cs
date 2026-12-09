namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record CreateBrewPlanDraftCommand(
    string IdempotencyKey,
    Guid SourceRecipeVersionId,
    string Name,
    string? RevisionName = null,
    BrewPlanTargetsInput? Targets = null,
    Guid? BeerStyleId = null,
    Guid? CalculationPolicyId = null,
    string? Notes = null,
    IReadOnlyList<BrewPlanIngredientInput>? Ingredients = null,
    IReadOnlyList<BrewPlanStepInput>? Steps = null,
    IReadOnlyList<BrewPlanEquipmentSelectionInput>? Equipment = null,
    IReadOnlyList<BrewPlanWaterGroupInput>? WaterGroups = null
);
