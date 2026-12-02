namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementSummary(
    Guid MeasurementId,
    Guid BrewSessionId,
    string Kind,
    Guid CurrentRevisionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    BrewMeasurementRevision CurrentRevision,
    IReadOnlyList<string> SelectedRoles
);
