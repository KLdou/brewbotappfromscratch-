using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionForecastMeasurement(
    Guid MeasurementId,
    Guid RevisionId,
    BrewMeasurementCorrectionInput Input
);
