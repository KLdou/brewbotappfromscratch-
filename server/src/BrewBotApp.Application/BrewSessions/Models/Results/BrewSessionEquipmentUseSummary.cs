namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionEquipmentUseSummary(
    Guid EquipmentUseId,
    Guid EquipmentId,
    Guid? PlanEquipmentId,
    string Role,
    string NameSnapshot,
    string? EquipmentKind,
    string? OperationalStatus,
    decimal? CapacityMl,
    int? Watts,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    Guid? EndEventId,
    long ConcurrencyVersion
);
