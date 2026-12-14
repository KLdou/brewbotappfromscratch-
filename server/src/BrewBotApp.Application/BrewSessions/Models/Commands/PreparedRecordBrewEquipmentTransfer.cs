namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedRecordBrewEquipmentTransfer(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    string TransferKind,
    Guid? SourceEquipmentUseId,
    Guid? TargetEquipmentId,
    Guid? TargetPlanEquipmentId,
    string? TargetRole,
    decimal? TransferredVolumeMl,
    DateTimeOffset? OccurredAt,
    string? Notes
);
