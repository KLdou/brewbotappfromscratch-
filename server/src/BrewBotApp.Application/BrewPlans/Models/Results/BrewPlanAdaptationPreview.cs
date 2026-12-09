using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanAdaptationPreview(
    CalculationStatus Status,
    Guid SourceRecipeId,
    Guid SourceRecipeVersionId,
    int SourceRevisionNumber,
    string SourceRecipeName,
    decimal? OriginalVolumeMl,
    string? OriginalVolumeBasis,
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    decimal? VolumeScaleFactor,
    decimal? EfficiencyScaleFactor,
    BrewPlanTargets CalculatedTargets,
    BrewPlanBeerStyle? BeerStyle,
    BrewPlanStyleComparison? StyleComparison,
    IReadOnlyList<BrewPlanAdaptedIngredientPreview> Ingredients,
    IReadOnlyList<BrewPlanAdaptedStepPreview> Steps,
    IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings,
    IReadOnlyList<BrewPlanIngredientAvailabilityPreview> Availability,
    IReadOnlyList<CalculationAssumption> Assumptions,
    IReadOnlyList<CalculationDiagnostic> Diagnostics,
    IReadOnlyList<string> MissingInputs
);
