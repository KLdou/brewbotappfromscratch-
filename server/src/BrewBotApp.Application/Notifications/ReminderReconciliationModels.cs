namespace BrewBotApp.Application.Notifications;

public static class ReminderNotificationStatuses
{
    public const string Pending = "Pending";
    public const string Sent = "Sent";
    public const string Acknowledged = "Acknowledged";
    public const string Failed = "Failed";
    public const string Superseded = "Superseded";
    public const string Cancelled = "Cancelled";
}

public enum ReminderCloseReason
{
    Cancelled = 0,
    Superseded = 1,
}

public sealed record ReminderReconciliationScope(Guid UserId, Guid BrewPlanId, Guid? BrewSessionId);

public sealed record ExistingReminderNotification(
    Guid NotificationId,
    Guid UserId,
    Guid? BrewPlanId,
    Guid? BrewSessionId,
    Guid? StepId,
    string Kind,
    string DeduplicationKey,
    DateTimeOffset PlannedAtUtc,
    DateTimeOffset? BasisActualStartAtUtc,
    int? DelaySeconds,
    int ScheduleGeneration,
    int? RepeatSeconds,
    string Status,
    DateTimeOffset? AcknowledgedAtUtc,
    long ConcurrencyVersion,
    DateTimeOffset? LastSuccessfulSentAtUtc = null
);

public sealed record OccupiedReminderGeneration(
    Guid UserId,
    string DeduplicationKey,
    int ScheduleGeneration
);

public sealed record ReminderReconciliationInput(
    ReminderReconciliationScope Scope,
    IReadOnlyList<ReminderSchedule.Candidate> Desired,
    IReadOnlyList<ExistingReminderNotification> Existing,
    DateTimeOffset Now,
    IReadOnlyList<OccupiedReminderGeneration>? OccupiedGenerations = null
);

public sealed record CloseReminderAction(
    Guid NotificationId,
    long ExpectedConcurrencyVersion,
    string DeduplicationKey,
    int ScheduleGeneration,
    ReminderCloseReason Reason,
    string TargetStatus
);

public sealed record UpdateReminderRepeatAction(
    Guid NotificationId,
    long ExpectedConcurrencyVersion,
    string DeduplicationKey,
    int ScheduleGeneration,
    int RepeatSeconds
);

public sealed record InsertReminderAction(
    Guid UserId,
    Guid BrewPlanId,
    Guid? BrewSessionId,
    Guid? StepId,
    string Kind,
    string DeduplicationKey,
    DateTimeOffset PlannedAtUtc,
    DateTimeOffset? BasisActualStartAtUtc,
    int? DelaySeconds,
    int ScheduleGeneration,
    int RepeatSeconds,
    string Status
);

public sealed record EffectiveReminderDue(
    Guid? NotificationId,
    string DeduplicationKey,
    int ScheduleGeneration,
    string Kind,
    string Status,
    DateTimeOffset DueAtUtc,
    bool IsDue
);

public sealed record ReminderReconciliationDecision(
    IReadOnlyList<CloseReminderAction> Closures,
    IReadOnlyList<UpdateReminderRepeatAction> RepeatUpdates,
    IReadOnlyList<InsertReminderAction> Inserts,
    IReadOnlyList<EffectiveReminderDue> EffectiveDueItems
);
