namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedCreateBrewPlanDraft(
    string IdempotencyKey,
    string RequestHash,
    Guid SourceRecipeVersionId,
    string Name,
    string? RevisionName,
    PreparedBrewPlanTargets Targets,
    Guid? BeerStyleId,
    Guid? CalculationPolicyId,
    string? Notes,
    IReadOnlyList<PreparedBrewPlanIngredient> Ingredients,
    IReadOnlyList<PreparedBrewPlanStep> Steps,
    IReadOnlyList<PreparedBrewPlanEquipmentSelection> Equipment,
    IReadOnlyList<PreparedBrewPlanWaterGroup> WaterGroups
);
