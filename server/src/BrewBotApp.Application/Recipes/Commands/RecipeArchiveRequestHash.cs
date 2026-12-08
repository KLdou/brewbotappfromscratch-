namespace BrewBotApp.Application.Recipes.Commands;

internal static class RecipeArchiveRequestHash
{
    public static string Compute(Guid recipeId, long expectedConcurrencyVersion)
    {
        var writer = new RecipeRequestHashWriter();
        writer.WriteString("ArchiveRecipe:v1");
        writer.WriteGuid(recipeId);
        writer.WriteInt64(expectedConcurrencyVersion);
        return writer.ComputeHexDigest();
    }
}
