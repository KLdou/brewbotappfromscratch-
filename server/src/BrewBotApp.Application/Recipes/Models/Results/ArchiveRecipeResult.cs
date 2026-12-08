namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record ArchiveRecipeResult(
    Guid OperationId,
    Guid RecipeId,
    string Name,
    DateTimeOffset ArchivedAt,
    long ConcurrencyVersion,
    int LinkedBrewPlanCount,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
