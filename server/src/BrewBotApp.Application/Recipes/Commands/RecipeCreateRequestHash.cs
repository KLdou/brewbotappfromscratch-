using BrewBotApp.Application.Recipes.Models.Commands;

namespace BrewBotApp.Application.Recipes.Commands;

internal static class RecipeCreateRequestHash
{
    public static string Compute(
        string name,
        string visibility,
        Guid? beerStyleId,
        PreparedRecipeTargets targets,
        Guid? calculationPolicyId,
        PreparedRecipeSource source,
        IReadOnlyList<PreparedRecipeIngredient> ingredients,
        IReadOnlyList<PreparedRecipeStep> steps,
        string? internalNotes,
        string? publicNotes
    )
    {
        var writer = new RecipeRequestHashWriter();
        writer.WriteString("CreateRecipe:v1");
        writer.WriteString(name);
        writer.WriteString(visibility);
        writer.WriteNullableGuid(beerStyleId);
        writer.WriteTargets(targets);
        writer.WriteNullableGuid(calculationPolicyId);
        writer.WriteSource(source);
        writer.WriteIngredients(ingredients);
        writer.WriteSteps(steps);
        writer.WriteNullableString(internalNotes);
        writer.WriteNullableString(publicNotes);
        return writer.ComputeHexDigest();
    }
}
