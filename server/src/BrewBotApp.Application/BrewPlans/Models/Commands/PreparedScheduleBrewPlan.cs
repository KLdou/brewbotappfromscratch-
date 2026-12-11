namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedScheduleBrewPlan(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    string SchedulePrecision,
    DateOnly? ScheduledOn,
    DateTimeOffset? ScheduledAt,
    string? ScheduleTimeZone
);
