namespace BrewBotApp.Application.BrewMeasurements.Models.Queries;

public sealed record BrewMeasurementListQuery(
    Guid BrewSessionId,
    string? Kind = null,
    string? Stage = null,
    DateOnly? ObservedFrom = null,
    DateOnly? ObservedThrough = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
