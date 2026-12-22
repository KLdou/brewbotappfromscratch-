namespace BrewBotApp.Application.BrewMeasurements.Models.Queries;

public sealed record BrewActualResultDetailsQuery(
    Guid BrewSessionId,
    Guid CalculationId,
    bool IncludeArchived = false
);
