namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanSchedule(
    string SchedulePrecision,
    DateOnly? ScheduledOn,
    DateTimeOffset? ScheduledAt,
    string? ScheduleTimeZone
);
