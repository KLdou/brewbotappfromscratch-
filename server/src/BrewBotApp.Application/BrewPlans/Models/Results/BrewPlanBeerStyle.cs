namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanBeerStyle(
    Guid BeerStyleId,
    string Standard,
    string StandardVersion,
    string DatasetRevision,
    string Code,
    string Name
);
