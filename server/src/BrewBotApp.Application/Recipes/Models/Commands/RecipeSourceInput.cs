namespace BrewBotApp.Application.Recipes.Models.Commands;

public sealed record RecipeSourceInput(
    string SourceKind = "Manual",
    string? SourceUrl = null,
    string? SourceName = null,
    string? SourceAuthor = null,
    string? SourceFormat = null,
    string? SourceRawJson = null
);
