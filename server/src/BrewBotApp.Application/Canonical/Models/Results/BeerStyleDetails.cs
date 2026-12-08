namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record BeerStyleDetails(
    Guid BeerStyleId,
    string Standard,
    string StandardVersion,
    string DatasetRevision,
    string Code,
    string Name,
    string? Description,
    BeerStyleRange OgBrix,
    BeerStyleRange FgBrix,
    BeerStyleRange AbvPercent,
    BeerStyleRange Ibu,
    BeerStyleRange ColorEbc,
    BeerStyleWaterTargets WaterTargets,
    Guid? SourceDocumentVersionId,
    bool IsActive,
    DateTimeOffset CreatedAt
);
