using BrewBotApp.Application.BrewMeasurements.Models.Queries;

namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultPage(
    BrewActualResultHistoryQuery Query,
    IReadOnlyList<BrewActualResultSummary> Items,
    int TotalRows,
    bool HasMore
);
