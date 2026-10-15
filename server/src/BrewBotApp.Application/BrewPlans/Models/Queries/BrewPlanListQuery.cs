namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanListQuery(
    string? Text = null,
    IReadOnlyList<string>? Statuses = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
