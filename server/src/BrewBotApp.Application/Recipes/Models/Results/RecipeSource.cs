namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeSource(
    string SourceKind,
    string? SourceUrl,
    string? SourceName,
    string? SourceAuthor,
    string? SourceFormat
);
