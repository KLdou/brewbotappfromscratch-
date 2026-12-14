namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record AffectedBrewPlanImpact(
    Guid BrewPlanId,
    string? PlanName,
    DateTimeOffset? ScheduledAt,
    DateOnly? ScheduledOn,
    decimal CurrentReservedAmount,
    decimal ProposedReductionAmount,
    decimal ResultingDeficitAmount
);
