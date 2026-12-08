using BrewBotApp.Application.WaterChemistry.Models.Queries;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterProfilePage(
    WaterProfileListQuery AppliedQuery,
    IReadOnlyList<WaterProfileSummary> Items,
    int TotalRows,
    bool HasMore
);
