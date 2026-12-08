namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record UpdateRecipeMetadataResult(
    Guid OperationId,
    RecipeDetails Recipe,
    bool CreatedNewRevision,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
