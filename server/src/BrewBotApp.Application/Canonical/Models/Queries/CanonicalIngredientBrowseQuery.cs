namespace BrewBotApp.Application.Canonical.Models.Queries;

public sealed record CanonicalIngredientBrowseQuery(
    string? Kind = null,
    IReadOnlyList<string>? TagKeys = null,
    string? Text = null,
    Guid? ParentId = null,
    bool IncludeInactive = false,
    int Offset = 0,
    int Limit = 50
);
