namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionStepProgressItem(
    Guid StepId,
    Guid? PlanStepId,
    Guid? ParentStepId,
    string Kind,
    string NameSnapshot,
    int Position,
    string Status,
    long ConcurrencyVersion,
    DateTimeOffset? EstimatedStartAt,
    DateTimeOffset? EstimatedEndAt,
    DateTimeOffset? ActualStartAt,
    DateTimeOffset? ActualEndAt,
    DateTimeOffset? ConfirmedAt,
    string? Notes,
    int? PlannedDurationSeconds,
    int? PlannedRelativeOffsetSeconds,
    decimal? PlannedTemperatureMinC,
    decimal? PlannedTemperatureMaxC,
    decimal? PlannedPhMin,
    decimal? PlannedPhMax,
    string? ExpectedMeasurement,
    string? PlannedDescription,
    long? ElapsedSeconds,
    long? RemainingSeconds,
    bool IsOverdue
);
