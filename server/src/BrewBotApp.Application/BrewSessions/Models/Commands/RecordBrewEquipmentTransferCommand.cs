namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record RecordBrewEquipmentTransferCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    string TransferKind,
    Guid? SourceEquipmentUseId = null,
    Guid? TargetEquipmentId = null,
    Guid? TargetPlanEquipmentId = null,
    string? TargetRole = null,
    decimal? TransferredVolumeMl = null,
    DateTimeOffset? OccurredAt = null,
    string? Notes = null
);
