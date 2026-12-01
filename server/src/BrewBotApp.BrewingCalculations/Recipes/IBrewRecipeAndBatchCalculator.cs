using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Recipes;

public interface IBrewRecipeAndBatchCalculator
{
    CalculationResult<OriginalGravityData> CalculateOriginalGravity(OriginalGravityRequest request);

    CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
        BatchRecalculationRequest request
    );

    CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request);

    CalculationResult<ColorData> CalculateColor(ColorRequest request);

    CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
        FermentationAndAlcoholRequest request
    );

    CalculationResult<HopSubstitutionData> SubstituteHop(HopSubstitutionRequest request);

    CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
        FermentableSubstitutionRequest request
    );

    CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request);

    CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request);

    CalculationResult<RecipeSummaryData> CalculateRecipeSummary(RecipeSummaryRequest request);
}
