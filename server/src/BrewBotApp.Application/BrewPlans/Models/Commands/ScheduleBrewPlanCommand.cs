namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record ScheduleBrewPlanCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    string SchedulePrecision,
    DateOnly? ScheduledOn = null,
    DateTimeOffset? ScheduledAt = null,
    string? ScheduleTimeZone = null
);
