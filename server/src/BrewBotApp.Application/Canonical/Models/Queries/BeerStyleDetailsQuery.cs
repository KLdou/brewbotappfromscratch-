namespace BrewBotApp.Application.Canonical.Models.Queries;

public sealed record BeerStyleDetailsQuery(Guid BeerStyleId, bool IncludeInactive = false);
