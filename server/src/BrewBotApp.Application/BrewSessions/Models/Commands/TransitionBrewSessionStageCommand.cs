namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record TransitionBrewSessionStageCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    string TargetStatus,
    string? StageKind = null,
    string? StageName = null,
    DateTimeOffset? OccurredAt = null,
    decimal? TargetTemperatureMinC = null,
    decimal? TargetTemperatureMaxC = null,
    Guid? StartStepId = null,
    Guid? CompleteStepId = null,
    Guid? FillEquipmentId = null,
    Guid? FillPlanEquipmentId = null,
    string? FillRole = null,
    string? Notes = null
);
