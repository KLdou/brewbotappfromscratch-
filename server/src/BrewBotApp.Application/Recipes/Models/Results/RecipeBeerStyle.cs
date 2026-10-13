namespace BrewBotApp.Application.Recipes.Models.Results;

public sealed record RecipeBeerStyle(
    Guid BeerStyleId,
    string Standard,
    string StandardVersion,
    string DatasetRevision,
    string Code,
    string Name
);
