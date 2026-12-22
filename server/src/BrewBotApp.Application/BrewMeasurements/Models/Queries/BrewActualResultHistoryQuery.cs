namespace BrewBotApp.Application.BrewMeasurements.Models.Queries;

public sealed record BrewActualResultHistoryQuery(
    Guid BrewSessionId,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
