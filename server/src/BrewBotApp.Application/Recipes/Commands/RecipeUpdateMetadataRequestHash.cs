using BrewBotApp.Application.Recipes.Models.Commands;

namespace BrewBotApp.Application.Recipes.Commands;

internal static class RecipeUpdateMetadataRequestHash
{
    public static string Compute(
        Guid recipeId,
        long expectedConcurrencyVersion,
        RecipeFieldPatch<string> name,
        RecipeFieldPatch<string> visibility,
        RecipeFieldPatch<string?> internalNotes,
        RecipeFieldPatch<string?> publicNotes,
        RecipeFieldPatch<Guid?> beerStyleId,
        RecipeFieldPatch<PreparedRecipeSource> source
    )
    {
        var writer = new RecipeRequestHashWriter();
        writer.WriteString("UpdateRecipeMetadata:v1");
        writer.WriteGuid(recipeId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(name);
        writer.WriteStringPatch(visibility);
        writer.WriteNullableStringPatch(internalNotes);
        writer.WriteNullableStringPatch(publicNotes);
        writer.WriteGuidPatch(beerStyleId);
        writer.WriteSourcePatch(source);
        return writer.ComputeHexDigest();
    }
}
