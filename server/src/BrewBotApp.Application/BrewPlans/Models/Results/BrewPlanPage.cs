using BrewBotApp.Application.BrewPlans.Models.Queries;

namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanPage(
    BrewPlanListQuery Query,
    IReadOnlyList<BrewPlanSummary> Items,
    int TotalRows,
    bool HasMore
);
