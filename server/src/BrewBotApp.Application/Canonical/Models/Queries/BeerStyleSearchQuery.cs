namespace BrewBotApp.Application.Canonical.Models.Queries;

public sealed record BeerStyleSearchQuery(
    string? Text = null,
    string? Standard = null,
    string? StandardVersion = null,
    string? Code = null,
    bool IncludeInactive = false,
    int Offset = 0,
    int Limit = 50
);
