namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedTransitionBrewSessionStage(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    string TargetStatus,
    string? StageKind,
    string? StageName,
    DateTimeOffset? OccurredAt,
    decimal? TargetTemperatureMinC,
    decimal? TargetTemperatureMaxC,
    Guid? StartStepId,
    Guid? CompleteStepId,
    Guid? FillEquipmentId,
    Guid? FillPlanEquipmentId,
    string? FillRole,
    string? Notes
);
