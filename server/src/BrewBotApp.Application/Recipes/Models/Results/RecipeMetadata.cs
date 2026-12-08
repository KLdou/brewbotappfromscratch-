namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeMetadata(
    Guid RecipeId,
    string Name,
    string Visibility,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    string? InternalNotes,
    string? PublicNotes,
    Guid? CopiedFromRecipeId,
    long ConcurrencyVersion
);
