namespace BrewBotApp.Application.Communication.BrewDay;

public sealed record BrewDayStepStatus(
    Guid StepId,
    string Name,
    string Status,
    long? RemainingSeconds,
    bool IsOverdue
);

public sealed record BrewDayStatusView(
    Guid BrewSessionId,
    string Status,
    int CompletedStepCount,
    int TotalStepCount,
    IReadOnlyList<BrewDayStepStatus> CurrentSteps,
    IReadOnlyList<BrewDayStepStatus> NextSteps
);

public sealed record BrewDayTimerItem(
    string Kind,
    Guid? StepId,
    string Status,
    DateTimeOffset PlannedAtUtc,
    DateTimeOffset NextDueAtUtc,
    bool IsDue,
    Guid? NotificationId
)
{
    public bool IsVirtual => this.NotificationId is null;
}

public sealed record BrewDayTimersView(
    Guid BrewSessionId,
    DateTimeOffset AsOfUtc,
    int TotalCount,
    int Offset,
    int Limit,
    bool IsEmpty,
    bool IsPartial,
    bool HasMore,
    IReadOnlyList<BrewDayTimerItem> Items
);
