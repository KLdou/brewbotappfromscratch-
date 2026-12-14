namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementChangePreview(
    Guid CurrentRevisionId,
    BrewObservationSnapshot CurrentObservation,
    IReadOnlyList<string> AffectedRoles,
    Guid? CurrentCalculationId,
    IReadOnlyList<string> Consequences,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string PreviewHash
);
