namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementSelection(
    Guid SelectionId,
    string Role,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);
