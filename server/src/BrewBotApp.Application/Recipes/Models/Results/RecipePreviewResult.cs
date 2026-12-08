using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipePreviewResult(
    CalculationStatus Status,
    RecipeSummaryData? Summary,
    RecipeBeerStyle? BeerStyle,
    RecipeStyleComparison? StyleComparison,
    IReadOnlyList<RecipePreviewIngredientResolution> Ingredients,
    IReadOnlyList<RecipePreviewSkippedIngredient> SkippedFromCalculation,
    IReadOnlyList<FormulaMetadata> Formulas,
    IReadOnlyList<CalculationAssumption> Assumptions,
    IReadOnlyList<CalculationDiagnostic> MissingInputs,
    IReadOnlyList<CalculationDiagnostic> Warnings,
    bool ReadyToSave,
    IReadOnlyList<string> SaveReadinessIssues
);
