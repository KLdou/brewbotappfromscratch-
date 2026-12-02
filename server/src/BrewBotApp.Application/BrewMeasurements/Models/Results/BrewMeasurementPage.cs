using BrewBotApp.Application.BrewMeasurements.Models.Queries;

namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementPage(
    BrewMeasurementListQuery Query,
    IReadOnlyList<BrewMeasurementSummary> Items,
    int TotalRows,
    bool HasMore
);
