namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionActualStep(
    Guid StepId,
    Guid? PlanStepId,
    Guid? ParentStepId,
    string Kind,
    string NameSnapshot,
    int Position,
    string Status,
    DateTimeOffset? EstimatedStartAt,
    DateTimeOffset? EstimatedEndAt,
    DateTimeOffset? ActualStartAt,
    DateTimeOffset? ActualEndAt,
    DateTimeOffset? ConfirmedAt,
    string? Notes
);
