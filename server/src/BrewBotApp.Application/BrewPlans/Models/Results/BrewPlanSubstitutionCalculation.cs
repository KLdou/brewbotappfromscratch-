using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanSubstitutionCalculation(
    CalculationStatus Status,
    Guid BrewPlanId,
    Guid RevisionId,
    Guid PlanIngredientId,
    string OriginalName,
    decimal OriginalAmount,
    string OriginalUnit,
    string? IngredientKind,
    string ReplacementName,
    Guid? ReplacementPackageId,
    Guid? ReplacementCanonicalIngredientId,
    Guid? ReplacementReferenceId,
    string ReplacementPropertyBasis,
    decimal? RecommendedAmount,
    string RecommendedUnit,
    decimal? MassRatio,
    BrewPlanSubstitutionPackageAvailability? PackageAvailability,
    IReadOnlyList<BrewPlanSubstitutionDifference> KnownDifferences,
    IReadOnlyList<CalculationAssumption> Assumptions,
    IReadOnlyList<CalculationDiagnostic> Diagnostics,
    IReadOnlyList<string> MissingInputs
);
