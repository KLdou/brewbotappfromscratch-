namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionBoilStepPreview(
    BrewSessionBoilStepSnapshot CurrentSelection,
    BrewSessionBoilStepSnapshot? ProposedSelection,
    Guid? CurrentCalculationId,
    IReadOnlyList<string> Consequences,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string PreviewHash
);
