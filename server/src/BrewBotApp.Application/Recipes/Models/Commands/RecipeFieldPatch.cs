namespace BrewBotApp.Application.Recipes.Models.Commands;

public readonly record struct RecipeFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static RecipeFieldPatch<T> Unchanged => default;

    public static RecipeFieldPatch<T> Clear => new(true, default);

    public static RecipeFieldPatch<T> Set(T value) => new(true, value);
}
