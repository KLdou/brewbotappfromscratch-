namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record PreparedRecipeSource(
    string SourceKind,
    string? SourceUrl,
    string? SourceName,
    string? SourceAuthor,
    string? SourceFormat,
    string? SourceRawJson
);
