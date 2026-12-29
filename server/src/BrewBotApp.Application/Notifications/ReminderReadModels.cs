namespace BrewBotApp.Application.Notifications;

public sealed record SessionRemindersQuery(Guid BrewSessionId, int Offset = 0, int Limit = 50);

public sealed record SessionReminderItem(
    string Kind,
    Guid? StepId,
    DateTimeOffset PlannedAtUtc,
    DateTimeOffset? BasisActualStartAtUtc,
    int? DelaySeconds,
    DateTimeOffset NextDueAtUtc,
    bool IsDue,
    int? EffectiveRepeatSeconds,
    int ScheduleGeneration,
    string Status,
    DateTimeOffset? LastSuccessfulSentAtUtc,
    Guid? NotificationId,
    long? ConcurrencyVersion
);

public sealed record SessionRemindersPage(
    Guid BrewSessionId,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    DateTimeOffset AsOfUtc,
    int TotalCount,
    int Offset,
    int Limit,
    IReadOnlyList<SessionReminderItem> Items
);
