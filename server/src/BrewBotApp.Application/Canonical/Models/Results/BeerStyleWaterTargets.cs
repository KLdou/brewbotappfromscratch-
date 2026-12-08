namespace BrewBotApp.Application.Canonical.Models.Results;

public sealed record BeerStyleWaterTargets(
    BeerStyleRange CalciumPpm,
    BeerStyleRange MagnesiumPpm,
    BeerStyleRange SodiumPpm,
    BeerStyleRange ChloridePpm,
    BeerStyleRange SulfatePpm,
    BeerStyleRange BicarbonatePpm,
    string? ChlorideSulfatePreference
);
