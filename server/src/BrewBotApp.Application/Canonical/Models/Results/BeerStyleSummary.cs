namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record BeerStyleSummary(
    Guid BeerStyleId,
    string Standard,
    string StandardVersion,
    string DatasetRevision,
    string Code,
    string Name,
    BeerStyleRange OgBrix,
    BeerStyleRange FgBrix,
    BeerStyleRange AbvPercent,
    BeerStyleRange Ibu,
    BeerStyleRange ColorEbc,
    bool IsActive
);
