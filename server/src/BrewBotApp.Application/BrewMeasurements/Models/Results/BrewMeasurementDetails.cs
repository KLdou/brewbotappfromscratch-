namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementDetails(
    Guid MeasurementId,
    Guid BrewSessionId,
    string Kind,
    Guid CurrentRevisionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    BrewMeasurementRevision CurrentRevision,
    IReadOnlyList<BrewMeasurementRevision> Revisions,
    IReadOnlyList<BrewMeasurementSelection> Selections
);
