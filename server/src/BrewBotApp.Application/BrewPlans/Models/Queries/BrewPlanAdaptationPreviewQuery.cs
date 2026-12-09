using BrewBotApp.Application.BrewPlans.Models.Commands;

namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanAdaptationPreviewQuery(
    Guid RecipeVersionId,
    decimal? TargetVolumeMl = null,
    string? TargetVolumeBasis = null,
    decimal? TargetEfficiencyPercent = null,
    string? TargetEfficiencyBasis = null,
    Guid? CalculationPolicyId = null,
    IReadOnlyList<BrewPlanEquipmentSelectionInput>? SelectedEquipment = null,
    IReadOnlyList<BrewPlanWaterSelectionPreviewInput>? WaterSelections = null,
    string? IbuMethod = null,
    decimal? PreBoilVolumeMl = null,
    decimal? YeastApparentAttenuationPercent = null,
    bool IncludeArchivedRecipe = false
);
