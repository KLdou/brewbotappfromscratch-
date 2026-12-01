namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionDetails(
    BrewSessionSummary Metadata,
    BrewSessionFrozenPlanReference FrozenPlanReference,
    IReadOnlyList<BrewSessionActualIngredient> ActualIngredients,
    IReadOnlyList<BrewSessionActualStep> ActualSteps,
    bool RemindersEnabled,
    string? InternalNotes,
    string? PublicNotes
);
