namespace BrewBotApp.Application.BrewMeasurements.Models.Queries;

public sealed record BrewMeasurementDetailsQuery(
    Guid BrewSessionId,
    Guid MeasurementId,
    bool IncludeArchived = false
);
