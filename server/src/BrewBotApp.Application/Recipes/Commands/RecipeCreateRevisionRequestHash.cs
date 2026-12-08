using BrewBotApp.Application.Recipes.Models.Commands;

namespace BrewBotApp.Application.Recipes.Commands;

internal static class RecipeCreateRevisionRequestHash
{
    public static string Compute(
        Guid recipeId,
        long expectedConcurrencyVersion,
        string? nameSnapshot,
        RecipeFieldPatch<Guid?> beerStyleId,
        PreparedRecipeTargets targets,
        RecipeFieldPatch<Guid?> calculationPolicyId,
        RecipeFieldPatch<PreparedRecipeSource> source,
        IReadOnlyList<PreparedRecipeIngredient> ingredients,
        IReadOnlyList<PreparedRecipeStep> steps
    )
    {
        var writer = new RecipeRequestHashWriter();
        writer.WriteString("CreateRecipeRevision:v1");
        writer.WriteGuid(recipeId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteNullableString(nameSnapshot);
        writer.WriteGuidPatch(beerStyleId);
        writer.WriteTargets(targets);
        writer.WriteGuidPatch(calculationPolicyId);
        writer.WriteSourcePatch(source);
        writer.WriteIngredients(ingredients);
        writer.WriteSteps(steps);
        return writer.ComputeHexDigest();
    }
}
