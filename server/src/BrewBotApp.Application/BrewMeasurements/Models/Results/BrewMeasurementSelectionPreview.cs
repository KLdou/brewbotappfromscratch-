namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewMeasurementSelectionPreview(
    string Role,
    string Action,
    BrewMeasurementSelectionSnapshot CurrentSelection,
    BrewMeasurementSelectionSnapshot? ProposedSelection,
    Guid? CurrentCalculationId,
    IReadOnlyList<string> Consequences,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string PreviewHash
);
